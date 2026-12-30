# 三種檢索方式怎麼比較

[文件導覽](README.md) · [設計取捨](decisions/0001-retrieval.md) · [Codex 實測](codex-verification.md)

## 目前版本

[76 題配對實驗](retrieval-experiment.md)列出逐步加入策略後的文件、段落、無答案提醒和快取成本。下方舊版紀錄保留各次的樣本和測試條件。

## 圖文檢索的驗證

[圖文檢索](image-retrieval.md)另測段落是否正確、圖片是否對應及內容是否一致。`--checks` 包含換圖後的發布、快取、失效 ID 和損壞副本修復。連線測試使用 `python Sample.Knowledge/tools/test_images.py`。工具清單已增至 17 支。

## 尺寸與海報測例

目前有 18 份規格和 34 個段落。[固定題庫](../Sample.Knowledge/Sample.Knowledge.RetrievalEval/golden-set.json)有 42 題指定預期文件，4 題應在篩選後查無資料。新增的六題涵蓋尺寸、名片、A2、A0 口語問句和同義改寫，以及 PDF 交件條件。

文件命中後仍需核對數值與圖片。[離線發布測試](../Sample.Knowledge/tools/test_publication.py)逐列驗算 8 種尺寸，並比對四張 PNG 的內容。[MCP 測試](../Sample.Knowledge/tools/test_images.py)核對兩種 A0 問法是否指向同一段落與附圖。

加入權威排序前的基準使用 .NET 10 和相同題庫，詞彙模式與 BGE-M3、Qdrant 融合模式各有 40/42 題首位命中、42/42 題在前三名命中，4/4 題負向篩選為空。兩個首位未命中的問句為「WAVE-A 還差幾格」與「校樣」，預期文件都排在第二位。

| 實際問句 | 融合首位段落 | 詞彙與向量首選 | 檢查重點 |
|---|---|---|---|
| 我想知道有哪些大小可以印? | `formats:0` | 一致 | 八種尺寸的成品及完稿寬高 |
| 那我想印a0海報要設定多少出血 | `poster:0` | 一致 | 取回[出血圖](../sample文件/assets/poster-bleed.png)，核對裁切線兩側的距離 |
| A0 滿版海報裁切線外要預留幾毫米？ | `poster:0` | 一致 | 改寫後對應同一段與同一張圖 |
| A2 海報成品尺寸 | `formats:0` | 不同 | 融合仍找到尺寸表，需要核對 A2 那一列 |

## 加入圖文檢索前的基準結果

下方紀錄為當時的 16 支工具和文字基準。更新圖片或語料後請重新評測，避免套用先前的向量成績。

當時的題庫比較同一批 16 份合成規格、29 段文字。36 題指定應命中的文件 ID，另外 4 題預期篩選後沒有結果。12 份現行規格都有測例。

| 路徑 | 首位命中 | 前三名命中 | 預期空結果 |
|---|---:|---:|---:|
| 詞彙 | 34/36 | 36/36 | 4/4 |
| 純向量，使用 BGE-M3 + Qdrant | 34/36 | 36/36 | 4/4 |
| 詞彙與向量名次融合 | 34/36 | 36/36 | 4/4 |

| 查詢 | 預期文件 | 詞彙 | 純向量 | 融合 |
|---|---|---|---|---|
| `PlanSheet` | pool | 第 1 | 第 3 | 第 1 |
| WAVE-A 還差幾格 | pool | 第 2 | 第 1 | 第 2 |
| 校樣 | proof | 第 2 | 第 2 | 第 2 |

- **方法名。** 純向量先取回合寄和紙材規格。完整英數詞的命中可讓拼版規格回到第一位。
- **具體印次。** 合寄規格也寫到 WAVE-A 還差一格。詞彙及融合的首位有局部證據。若要核對這一批的真實格數，應再查 `sheet_plan`，並讀[開印條件](../sample文件/current/pool.md)。
- **短問句。** 三條路徑都先找到[提示上線說明](../sample文件/releases/proof-guide.md)。若要確認目前的簽樣效力，需要讀[現行校樣規格](../sample文件/current/proof.md)。

這份題庫和語料由同一示範情境產生。命中文件無法保證命中正確章節，更不能代表使用者任務成功率。4 題負向篩選只驗證範圍。另用「火星氣壓」查向量服務，得到 `SemanticOnly` 與複查提示，仍會回傳候選，尚未建立通用拒答機制。

## 重跑

模型使用 `BAAI/bge-m3`，修訂版 `5617a9f61b028005a4858fdac845db406aefb181`，ONNX、float32、CLS、1024 維。TEI CPU 1.8.1，Qdrant 1.15.5。依 [Docker 指南](docker-mcp.md)啟用完整組態後，在相同 PowerShell 工作階段執行。

```powershell
docker compose run --rm --no-deps eval --checks
docker compose run --rm --no-deps eval --compare
docker compose run --rm --no-deps -e SHOP_MODE=local eval
docker compose run --rm --no-deps eval --dense-only
docker compose run --rm --no-deps eval
docker compose run --rm --no-deps eval --vector-contract
python Sample.Knowledge/tools/audit.py
python Sample.Knowledge/tools/test_publication.py
python Sample.Knowledge/tools/smoke.py
python Sample.Knowledge/tools/scenarios.py
python Sample.Knowledge/tools/test_images.py
python Sample.Knowledge/tools/test_query_log.py
```

[評測程式](../Sample.Knowledge/Sample.Knowledge.RetrievalEval/Program.cs)以穩定文件 ID 計算名次。詞彙與融合模式要求前三名找齊全部正向題、首位至少 80%、空範圍全部正確。純向量作為對照組，列出命中率，僅把範圍錯誤設為阻擋條件。

## 早期文字基準的其他驗證

| 測試 | 這次觀察到的結果 |
|---|---|
| [邏輯與故障注入](../Sample.Knowledge/Sample.Knowledge.RetrievalEval/Checks.cs) | 26 項通過，含版次、門檻、名次融合、失敗時保留上一版、快取重用和移除文件保護 |
| 真實向量服務 | 首次計算 29 段，原樣重跑 0 段。精確回查、元件別名與歷史篩選通過 |
| [工具介面](../Sample.Knowledge/tools/smoke.py) | 16 支唯讀工具皆可呼叫 |
| [固定情境](../Sample.Knowledge/tools/scenarios.py) | 兩種服務模式各跑 29 次預定呼叫，六題全通過 |
| [發布保護](../Sample.Knowledge/tools/test_publication.py) | 3 項通過，涵蓋設定與索引排除、測試用金鑰值，以及額外欄位阻擋匯出 |

使用本機 .NET 10 時也能按[首頁](../README.md#本機執行)執行詞彙及故障測試。[CI](../.github/workflows/verify.yml)驗證詞彙模式，模型和外部 AI 需另跑。`vector_contract.py` 是選用的 32 維測試替身，與上述真實模型測量分開。
