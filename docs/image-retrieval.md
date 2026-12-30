# 圖文檢索設計｜哪張圖能回答這個問題？

[文件導覽](README.md) · [架構](architecture.md) · [工具](tools.md) · [測試案例](../Sample.Knowledge/tools/test_images.py)

「印製過程要怎麼印？」和「WAVE-A 試算」都能查到[拼版開印門檻](../sample文件/current/pool.md)。前者要看作業順序，後者要看 8 格如何變成 11 格。若只憑文件 ID 取第一張圖，至少有一題會拿錯。

## 先試兩次查詢

下載專案並打開[離線導覽的規格查證](index.html#rules)。依序試以下問句，展開第一筆結果內的附圖。離線頁使用隨頁保存的詞彙檢索結果與已核對的 PNG，可直接比較兩題。實際的 AI 選圖與工具呼叫需要自己的 MCP 用戶端。

| 問題 | 命中段落 | 預期附圖 |
|---|---|---|
| 印製過程要怎麼印？ | 拼版開印門檻 → 印製過程與印後處理 | [流程與等待原因](../sample文件/assets/print-flow.png) |
| WAVE-A 試算 | 拼版開印門檻 → WAVE-A 試算 | [一張紙的格數變化](../sample文件/assets/sheet-plan.png) |
| 那我想印a0海報要設定多少出血 | 海報規格、出血設定與完稿檢查 → A0 海報要設定多少出血 | [出血、裁切與文字安全線](../sample文件/assets/poster-bleed.png) |
| 校樣確認版次 | 校樣確認與版次 → 哪些稿件可以拼版 | [校樣與稿件的版本差異](../sample文件/assets/proof-check.png) |

![從簽樣到印後乾燥，標出三種等待原因](../sample文件/assets/print-flow.png)

圖中的「可以安排開印」只描述滿足排程條件。查訂單現況請再呼叫 `sheet_plan`。如要回答簽樣後的假設情境，另外使用 `preview_approval`，勿把試算當成已完成的操作。

## 一次查詢的資料流

```mermaid
sequenceDiagram
  participant A as 使用者的 AI
  participant M as MCP
  participant Q as 文字檢索與 Qdrant
  participant P as 圖片儲存目錄
  A->>M: find_sources(query, scope)
  M->>Q: 檢索符合範圍的段落
  Q-->>M: 段落鍵、相似度、圖片引用
  M-->>A: 原文、狀態、出處、images
  opt 回答需要圖解
    A->>M: document_image(imageId, scope)
    M->>M: 確認發布版本、文件狀態及範圍
    M->>P: 依內容摘要讀取
    P-->>M: PNG
    M-->>A: 來源與圖說、MCP image 內容
  end
```

1. **用文字找到段落。** BGE-M3 將標題、節名和文字向量化，和詞彙名次一起決定候選。前三筆優先取不同文件，再補回其他段落。只有出現在該段的圖片才隨結果傳回引用。詞彙模式沿用相同的段落對應。
2. **檢查這張圖是否相關。** AI 先看 `hits[].source.images[]` 的 `alt`。每筆另含 `imageId`、`sha256` 和 `mimeType`。搜尋回應不含圖片位元組。圖說、檔名和像素不參與向量化，這個範例也沒有 OCR 或以圖搜圖。
3. **按需要取原圖。** AI 把上一步取得的 ID 和相同的 `project`、`component`、`platform` 傳給 `document_image`。第一個內容區塊是附有文件 ID、段落鍵、節名、圖說和摘要的文字。第二個是標準 MCP `image` 區塊，媒體類型為 `image/png`。圖片顯示方式取決於用戶端。
4. **保留證據邊界。** 第一段沒有圖時，先看後續相關段落，再用更具體的詞找相關章節。若仍然缺圖或工具失敗，依文字作答並註明限制。用戶端須有讀圖能力才可進一步解讀圖像。

## 圖片如何跟著文件更新

作者將經過人工審閱的 PNG 放進 `sample文件/assets/`。在要說明的段落末尾獨立放一行 Markdown 圖片引用，確保文字與引用被切在同一段。以下是[拼版規格](../sample文件/current/pool.md)的寫法。

```markdown
![從簽樣到印後乾燥的五個步驟及三種等待原因](../assets/print-flow.png)
```

| 階段 | 設計與取捨 |
|---|---|
| [載入文件](../Sample.Knowledge/src/Sample.Knowledge.Core/FigureLibrary.cs) | 文件位於一層子目錄。引用限指定位置與小寫英數、連字號檔名。單段至多 4 張，單張最多 2 MiB，單邊至多 4096 像素。檢查 PNG 標頭、尺寸、結尾及連結路徑，發布者仍須檢查圖中文字和來源。 |
| [發布](../Sample.Knowledge/src/Sample.Knowledge.Core/IngestionRunner.cs) | 以 SHA-256 命名圖片本體。圖片 ID 同時綁定段落鍵、段內次序、檔名和內容摘要。同一檔案可共用儲存空間，各處引用獨立。圖說或圖片變動會改變文件版本。純換圖可重用原文字向量。 |
| [查詢](../Sample.Knowledge/src/Sample.Knowledge.Core/VectorStore.cs) | 每個 Qdrant 點保存 `images`。查詢期間核對索引與本機目錄的引用，發現不一致便拒絕混用。 |
| [取圖](../Sample.Knowledge/src/Sample.Knowledge/Tools/AiSkillTools.cs) | 只在當前目錄中依 ID 查找，重驗檔案摘要。向量模式還要核對啟用版本和模型。舊讀取器、失效 ID、錯誤範圍或破損檔案均不傳圖。舊工具 `proof_diagram` 仍可按文件 ID 取校樣 SVG 原文。 |

完整 Docker 組態將原始文件、向量索引狀態、PNG 副本及查詢紀錄分開管理。索引程序寫入 `<TIDEPRINT_DATA>/images/`。MCP 以唯讀方式掛載於 `/figures`。本機 .NET 向量模式預設使用狀態目錄下的 `images/`，可透過 `SHOP_IMAGE_DIR` 指定位置。詞彙模式直接讀經審閱的來源檔。

## 維護與驗收

- **換圖或移除。** 更新圖文並審閱後，重新執行 ingestion，再重建 MCP 讀取器。即使只改圖也要發布。未引用的舊物件可留作回復，不會由舊 ID 繼續提供。未實作自動清理，清除前須核對保留版本。若副本遺失或內容遭替換，重跑索引可從正本補回。
- **可見範圍。** 只有 `Current` 文件發布新圖片引用，即使查詢包含歷史也是如此。此公開範例共用一份合成語料，查詢條件由用戶端提供。圖片 ID 和篩選欄位都沒有身分驗證功能。若接入不同權限的文件，兩次工具呼叫都要依登入身分強制套用可見範圍。
- **測試。** [核心測試](../Sample.Knowledge/Sample.Knowledge.RetrievalEval/Checks.cs)涵蓋換圖不重算向量、檔案修復、越界路徑和版本切換。[整合測試](../Sample.Knowledge/tools/test_images.py)會比對四張 PNG 與檔案原始位元組，並測試錯誤範圍、無效 ID 和舊 SVG 工具。
- **紀錄。** [Query Log](query-log.md)涵蓋 `find_sources`。取圖不另寫一筆搜尋紀錄，也不會將圖片內容寫入 Log。

依[Docker 設定](docker-mcp.md)啟動服務後，在專案根目錄執行 `python Sample.Knowledge/tools/test_images.py`。接著在自己的 AI 用戶端輸入以下問題，觀察它使用的段落與圖片 ID 是否一致。

> 印製過程要怎麼印？請先查現行規格，從命中的段落取回流程圖，搭配圖片解釋哪些情況需要等待。請附上來源。
