# 用桌面版 AI 測試 Sample.Knowledge 的 MCP 工具

[文件導覽](README.md) · [Codex 實測證據](codex-verification.md) · [測試範圍與限制](evaluation.md)

## 1　選擇一種啟動方式

首次使用請先啟動 Docker Desktop 並切換到含 `compose.yaml` 的儲存庫根目錄。若要重現 [Codex 實測](codex-verification.md)，直接採用方式 B。兩種組態使用同一個 MCP 連接埠。

### A　詞彙模式

以下指令使用 PowerShell。第一次建置會下載 .NET 10 SDK 及執行環境，請先預留磁碟空間。已經有本機映像時，只要執行第二行和第三行即可。

```powershell
docker compose build mcp
docker compose up -d --wait
docker compose ps
```

看到 healthy 後，瀏覽 [展示頁](http://127.0.0.1:6254/) 或 [資料概況](http://127.0.0.1:6254/api/overview)。此組態使用 18 份合成規格和詞彙檢索。AI 用戶端負責選擇工具和整理答案，容器不需要 LLM 金鑰。

### B　完整向量模式（BGE-M3、TEI、Qdrant）

`compose.vector.yaml` 疊加於 `compose.yaml`。先準備專案以外的環境檔，指定 `TIDEPRINT_DATA`（絕對路徑，Windows 可用正斜線）、`BGE_REVISION`（見 [模型測試版本](evaluation.md)）及 `QDRANT_API_KEY`（自行產生的高強度隨機值）。請勿提交環境檔或模型。

以下範例在專案外建立專用目錄及新環境檔。已有環境檔時沿用它，請勿覆蓋。若要把資料放在另一顆磁碟，將 `$data` 指向自己選定的獨立資料夾。

```powershell
$data = Join-Path $HOME 'TideprintData'
$config = Join-Path $data 'vector.env'
if (Test-Path -LiteralPath $config) { throw "請沿用現有環境檔" }
New-Item -ItemType Directory -Force -Path (Join-Path $data 'index') | Out-Null
$revision = '5617a9f61b028005a4858fdac845db406aefb181'
$key = [Guid]::NewGuid().ToString('N') + [Guid]::NewGuid().ToString('N')
$settings = @("TIDEPRINT_DATA=$($data.Replace('\','/'))", "BGE_REVISION=$revision", "QDRANT_API_KEY=$key")
[IO.File]::WriteAllLines($config, $settings, [Text.UTF8Encoding]::new($false))
```

從 [BAAI/bge-m3](https://huggingface.co/BAAI/bge-m3/tree/5617a9f61b028005a4858fdac845db406aefb181) 取得同一版的 config.json、tokenizer.json、tokenizer_config.json、special_tokens_map.json、1_Pooling/config.json、onnx/model.onnx、onnx/model.onnx_data，保留目錄結構放在 `<TIDEPRINT_DATA>/models/bge-m3-<BGE_REVISION>`。建立可供容器寫入的 `<TIDEPRINT_DATA>/index`。資料庫使用 Docker 管理的具名卷。

以下 PowerShell 指令適用 Windows。在同一個終端機執行，依提示輸入環境檔的完整路徑。

```powershell
$env:COMPOSE_ENV_FILES = (Resolve-Path -LiteralPath (Read-Host '請輸入環境檔完整路徑')).Path
$env:COMPOSE_PATH_SEPARATOR = ';'
$env:COMPOSE_FILE = 'compose.yaml;compose.vector.yaml'
docker compose build ingest mcp
docker compose up -d qdrant tei
$ready = $false
foreach ($attempt in 1..90) {
    docker compose exec -T tei curl -fs --max-time 5 http://localhost/health
    if ($LASTEXITCODE -eq 0) { $ready = $true; break }
    Start-Sleep -Seconds 4
}
if (!$ready) { throw "請檢查 docker compose logs tei" }
```

等健康檢查成功後再繼續。首次暖機需要時間。TEI 的批次上限為 512 tokens；長文件請先切段。查詢與索引端要求不截斷。

```powershell
docker compose run --rm --no-deps ingest
docker compose up -d --no-build --wait --force-recreate --no-deps mcp
docker compose run --rm --no-deps eval
docker compose run --rm --no-deps eval --compare
python Sample.Knowledge/tools/scenarios.py
python Sample.Knowledge/tools/test_images.py
```

查 `/api/overview` 應顯示 TEI + Qdrant。以 MCP 呼叫 find_sources 應回傳 `tei-qdrant`，可核對原文、兩路名次與融合結果。只有 MCP 對主機開放本機連接埠。

此組態會在 `<TIDEPRINT_DATA>/logs/queries.jsonl` 存放[查詢摘要](query-log.md)。若要關閉，請在外部環境檔加上 `TIDEPRINT_QUERY_LOG=off`，再重建 MCP 容器。

## 2　讓 ChatGPT／Codex 桌面版載入工具

開啟「設定 → MCP 伺服器」。如果已經看見 tideprint，直接確認啟用並選 Restart。否則新增 Streamable HTTP 伺服器，名稱 `tideprint`，網址 `http://127.0.0.1:6254/mcp`，儲存後重啟。也可以選用以下 CLI 指令登記，不需重複設定。

```powershell
codex mcp add tideprint --url http://127.0.0.1:6254/mcp
codex mcp get tideprint
```

開啟本機新對話，在輸入框鍵入 `/mcp` 查看連線。確認有 tideprint 再測試。若找不到，先查 Docker 健康狀態，再重啟 MCP 連線或桌面應用程式。瀏覽器能開展示頁只能證明 HTTP 服務可用。以桌面版的工具呼叫紀錄確認 AI 實際使用了 MCP。可參考 [OpenAI 官方說明](https://developers.openai.com/codex/mcp/)。

**評測與快取。** `--compare` 在同一批候選上依次加入權威、補段、信心提示和同分判斷，見[評測結果](retrieval-experiment.md)。新版使用 `inputs-v1`，首次預熱與重建請見[維護手冊](operations.md)。

**圖文檢索。** 這版變更了索引格式。第一次使用時請建置 ingest 與 mcp，重新發布索引，再重建 MCP 服務。主機需提供可寫入的 `<TIDEPRINT_DATA>/images/`，查詢服務唯讀此目錄。以自己的 AI 問「印製過程要怎麼印？請取得原始附圖」，核對 `find_sources` 和 `document_image` 是否取自同一段落。詳見[圖文檢索設計](image-retrieval.md)。

## 3　可直接複製的六題

下列整段可在新對話一次貼上，也可分題提問。若想測試 AI 能否自行選對工具，先不要提供後面的參考答案。

若使用方式 B 且想對照 [Codex 當次驗證](codex-verification.md)，請在題目前補上以下要求。方式 A 的搜尋模式會回傳 `local`，可省略這項要求。

> 先用 find_sources 查「拼版開印門檻」，保留 mode、topScore 與 band。若 mode 並非 tei-qdrant，停止並回報。後續依查到的證據選工具，可跨題重用結果。試算後重查原印次、各筆訂單阻擋與簽樣版次。

```text
請實際使用 tideprint MCP 工具依序完成六題。不要從本機檔案或終端機讀答案。
請用 guidebook 列出並讀取四份 Skill。每題依需要查規則、資料或關係，列出實際呼叫過的工具、
取得的資料、規格來源（含日期、狀態）與仍需人工確認的部分。
若連不上 tideprint，請停止並告知，不要用推測作答。

1. 開發盤點：有 9 格就一定能印嗎？請查 WAVE-C 的合格格數、用紙需求與庫存。
2. 企劃確認：BAG-1 裡有一筆能印，可以先寄嗎？請核對所有相關印次。
3. 交付審查：分別限定 Festival、Lagoon 檢索。提案和現行版的門檻有何差異？是否要一起改？
4. 規則追溯：有人說 6 格就能印。請包含歷史文件，找出依據與後續版本，區分文件日期和上線時間。
5. 變更影響：若換圖後要沿用簽樣，誰讀寫 ProofStamp？studio 的下游有哪些？誰負責核對？
6. 客服追查：INK-41 已付款也已簽樣，為何仍等候？請核對同批其他訂單。
   再試算 INK-42 確認最新版後的變化，比較試算前後三個查詢結果。能否保證明天到貨？請附上不揭露其他訂單的回覆。
```

## 4　核對證據

| 情境 | 可核對的工具 | 預期觀察 |
|---|---|---|
| 開發 | find_sources、sheet_plan、paper_catalog | WAVE-C 有 13 格、需 2 張、DUNE 庫存 0。達標仍缺紙 |
| 企劃 | parcel_plan、sheet_plan | BAG-1 涉及 WAVE-A、WAVE-B，分別為 POOLING 與 READY，整袋 WAIT_ALL。袋內 5 加 8 共 13 格，只需 1 個外封 |
| 交付 | guidebook、find_sources | 7 格限展會提案，現行一般印次 9 格。不能套用未生效提案 |
| 歷史 | find_sources，includeHistory=true | 舊版 2032-01-10 為 6 格，現行文件 2032-04-08 為 9 格。實際部署時間未確認 |
| 影響 | data_usage、component_map | studio 寫，press 和 help 讀，另有 finish 和 packing 需複查。studio 由稿件工作室維護 |
| 客服 | order_holds、run_trace、proof_check、preview_approval、sheet_plan | INK-41 無缺件。INK-42 只簽到第 2 版，稿件已到第 3 版。整批 8 格，試算 11 格，重查仍 8 格 |

## 5　重跑、停止與移除

可選用 Python 3.10 以上直接跑 MCP 介面測試。這會驗證預先指定的工具流程，無法評估 LLM 是否能自主選對工具。

```powershell
python Sample.Knowledge/tools/smoke.py
python Sample.Knowledge/tools/scenarios.py
python Sample.Knowledge/tools/test_images.py
```

只改 `docs/` 下的工程文件，無須重啟服務。若修改 `sample文件` 的語料或元件目錄，請依啟動方式更新。

- **方式 A**　用 `docker compose restart mcp` 重讀掛載的語料。
- **方式 B**　保留方式 B 的環境設定，確認 TEI 與 Qdrant 正常。先執行 `docker compose run --rm --no-deps ingest`，成功後再執行 `docker compose restart mcp` 和 `docker compose run --rm --no-deps eval`。若索引更新中斷，參照[復原順序](operations.md)。
- **程式或 Skill 異動**　重新建置受影響的映像並啟動服務。若修改切塊或索引邏輯，先確認索引相容性，再依方式 B 重建工作映像、更新索引及重跑評測。

本機服務沒有對外授權機制，請保留 127.0.0.1 的連接埠限制。只使用合成範例，送入 AI 用戶端的工具結果可能由該用戶端的模型服務處理。

- 停止容器用 `docker compose stop`，下次用 `docker compose up -d --wait`。
- 不再使用此設定時，才執行 `codex mcp remove tideprint`。這會移除使用者層級的連線設定。
