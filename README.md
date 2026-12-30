# Sample.Knowledge｜從一張訂單看懂 MCP 知識平台

**顧客已付款，也確認了最新稿件，為什麼還不能印？**

潮汐印所是一間虛構的客製紙品電商。紙卡可由不同顧客共用一張印紙，單筆訂單合格，整批仍可能要等。海報則依成品尺寸單獨輸出。這個專案讓開發、企劃與客服從同一個 MCP 入口查規格、核對資料，並把結論追到原文和程式。

| 想了解什麼 | 從這裡開始 | 約需 |
|---|---|---|
| 看一個問題怎麼解決 | [第一層 · 追查一筆訂單](#第一層-追查一筆訂單) | 3 分鐘 |
| 看設計如何取捨 | [第二層 · 閱讀架構與決策](#第二層-閱讀架構與決策) | 15 分鐘 |
| 自己跑工具、模型和測試 | [第三層 · 重現整個流程](#第三層-重現整個流程) | 1–2 小時，另加模型下載時間 |

[全部文件](docs/README.md) · [檢索前後比較](docs/retrieval-experiment.md) · [六個應用情境](docs/cases.md) · [Codex 實測](docs/codex-verification.md) · [English](docs/english.md)

## 第一層 追查一筆訂單

下載專案後開啟 [docs/index.html](docs/index.html)。可直接在瀏覽器開啟離線檔，GitHub 的檔案頁會顯示原始碼。

1. **查個別資格。** 選 INK-41。顧客已確認最新稿件，這筆訂單沒有需要補做的動作。
2. **找出整批卡在哪。** 切到 INK-42。稿件是第 3 版，簽樣仍停在第 2 版，這筆 3 格暫時不能計入。其餘兩筆共 8 格。
3. **回到知識庫。** 在「規格查證」查拼版開印門檻。[一般印次](sample文件/current/pool.md)至少要 9 格，且紙張足夠。[展會的 7 格方案](sample文件/proposals/trial.md)還在提案階段。
4. **試算下一步。** 如果 INK-42 確認新版，印次變成 11 格，符合開印條件。切回原始狀態仍是 8 格。

![INK-42 的版本差異與 WAVE-A 的 8 格試算起點](docs/demo.png)

**展示範圍**　網頁涵蓋客服排查、規格查證與變更影響。離線頁使用預錄回應，本機網頁向 HTTP API 查詢。兩者均不含 AI 助理或 LLM。完整的自然語言查詢、選用工具與整理證據，需要用自己的 AI 用戶端連接 MCP。

**為什麼找到海報規格還會漏答？** 一個問題可能同時要查出血與交件格式。試著對照[五組排序與證據提示的實驗](docs/retrieval-experiment.md)，看每份文件只取一段會漏掉什麼，以及什麼時候該請 AI 再核對。

**試試圖文檢索。** 打開[離線規格查證](docs/index.html#rules)，先問「印製過程要怎麼印？」再選「WAVE-A 試算」，按「查看附圖」。同一份規格會依命中段落分別顯示流程圖和拼版圖。頁面內嵌的是已核對的範例，實際的 AI 取圖流程見[圖文檢索設計](docs/image-retrieval.md)。

**尺寸與出血。** 在導覽中選「我想知道有哪些大小可以印?」，比較[成品與含出血尺寸](sample文件/current/formats.md)。再選「那我想印a0海報要設定多少出血」，展開[海報規格](sample文件/current/poster.md)的附圖。這兩題示範知識庫如何用表格回答規格問題，再用圖說明裁切線內外的差異。

## 第二層 閱讀架構與決策

```mermaid
flowchart LR
  A[使用者自己的 AI] --> M[唯讀 MCP Server]
  M --> S[Skill 查詢指引]
  M --> K[文件檢索與段落圖片引用]
  M --> F[依圖片 ID 取回 PNG]
  I --> F
  M --> D[合成訂單與試算]
  M --> G[元件關係與資料讀寫]
  P[版本化規格] --> K
  P --> I[手動發布索引]
  I --> V[BGE-M3 與 Qdrant]
  K --> V
```

| 工程問題 | 設計決定 | 怎麼驗證 |
|---|---|---|
| 哪份規格今天適用？ | [查法、現行規格和歷史脈絡分層](docs/knowledge-platform-design-principles.md)，分開判斷內容相關性與效力 | 對照現行、提案、討論與已被取代的規格 |
| 查詢很短，怎麼知道為何命中？ | [檢索服務](Sample.Knowledge/src/Sample.Knowledge.Core/DocumentSearchService.cs)保留詞彙及向量各自的名次 | [比較詞彙、向量與融合](docs/evaluation.md)，查看首位失敗案例及改進結果 |
| 換圖後沿用舊簽樣會影響誰？ | [元件圖](sample文件/_catalog.json)分開記錄直接讀寫與傳遞依賴 | 比較 ProofStamp 的讀取者和 studio 的下游 |
| 如果改了條件，資料會跟著改嗎？ | [副本試算](Sample.Knowledge/src/Sample.Knowledge.Core/Commerce.cs)分開計算個別、印次與合寄 | [Codex 實測](docs/codex-verification.md)重查印次、逐筆阻擋及簽樣 |
| 更新索引中途失敗怎麼辦？ | [每版獨立建庫](Sample.Knowledge/src/Sample.Knowledge.Core/IngestionRunner.cs)，完成核對後切換 | [故障測試](Sample.Knowledge/Sample.Knowledge.RetrievalEval/Checks.cs)模擬寫入中斷與筆數不足 |

想知道「為什麼這次只找到兩份文件」？[輕量版查詢紀錄](docs/query-log.md)用本機 JSONL 保留檢索條件、結果與耗時，預設不存搜尋原文。

建議接著讀[架構圖與資料流](docs/architecture.md)、[檢索決策](docs/decisions/0001-retrieval.md)和[目前限制](docs/knowledge-platform-risk-assessment.md)。

## 第三層 重現整個流程

在儲存庫根目錄啟動 Docker Desktop 後執行。以下使用預設詞彙模式，不需下載模型。

```sh
docker compose up -d --build --wait
python Sample.Knowledge/tools/smoke.py
python Sample.Knowledge/tools/scenarios.py
```

打開[本機導覽](http://127.0.0.1:6254/)，或將支援 Streamable HTTP 的 AI 用戶端連到 `http://127.0.0.1:6254/mcp`。若要使用完整向量模式，請依 [Docker 串接與六題](docs/docker-mcp.md)準備 TEI、BGE-M3 與 Qdrant。服務只供本機合成資料使用。

**第一個可以問 AI 的問題**

> 請使用 tideprint MCP 查 INK-41 為什麼還在等。先查個別阻擋，再查印次與現行規格。引用原文和日期，並說明是否需要這位顧客重簽。證據不夠時請明說。

### 本機執行

也可使用 .NET 10 SDK，在根目錄執行。首次還原需要連線至 NuGet。請先停止占用相同連接埠的容器。

```sh
dotnet restore Sample.Knowledge/Sample.Knowledge.slnx --locked-mode
dotnet build Sample.Knowledge/Sample.Knowledge.slnx --no-restore
dotnet run --no-build --project Sample.Knowledge/Sample.Knowledge.RetrievalEval -- --checks
dotnet run --no-build --project Sample.Knowledge/Sample.Knowledge.RetrievalEval
dotnet run --no-build --project Sample.Knowledge/src/Sample.Knowledge
```

想自己新增規則，可以從[語料正本](sample文件/README.md)、[改版清單](docs/knowledge-layer-definition.md)與[發布程序](docs/operations.md)開始。全部角色、日期、規格與交易均為虛構資料。服務沒有真實商店連線、付款、代客簽樣或出貨權限。
