# 為什麼把判斷、檢索和關係查詢分開

[文件導覽](README.md) · [設計原則](knowledge-platform-design-principles.md) · [檢索模式決策](decisions/0001-retrieval.md) · [已知風險與限制](knowledge-platform-risk-assessment.md)

[圖文檢索](image-retrieval.md)把圖片引用綁到命中段落，MCP 用戶端按需取回圖片。

一張紙印十二格，店家允許不同顧客共用同一印次。顧客看到「已付款」時，客服還需要知道稿件是否簽樣、同一印次有多少合格格數、整張紙夠不夠，以及另一個印次是否拖住合寄袋。這些問題需要不同的證據。

```mermaid
flowchart LR
  web[展示頁] --> api[ASP.NET Core]
  client[MCP 用戶端] --> tools[唯讀工具]
  tools --> rules[訂單快照與純函式]
  tools --> skills[工作流程]
  api --> rules
  api --> search[DocumentSearchService]
  tools --> search
  tools --> figures[依段落引用按需取圖]
  figures --> files[已發布的唯讀圖片]
  ingest --> files
  tools --> graph[元件圖與讀寫對照]
  git[版本化文件與目錄] --> graph
  git --> chunks[Catalog 與 Chunker]
  chunks --> local[離線詞彙索引]
  local --> search
  chunks --> ingest[IngestionRunner]
  ingest --> cache[精確輸入向量快取與版本切換]
  ingest --> tei[TEI]
  ingest --> db[(Qdrant)]
  search --> tei
  search --> db
```

## 讓訂單條件能單獨測試

訂單的 Eligible 是「已付款」且「簽樣版次等於最新稿件」。PlanSheet 只加總合格格數，以每張 12 格算出需求張數，先判斷 9 格門檻，再判斷是否缺紙。合寄袋以全部訂單及所屬印次判定，只回答能否排程。這個模型假設一種紙在快照中只分給一個印次，沒有做跨批庫存鎖定。

PreviewApproval 把一筆訂單換成簽樣完成的副本，其他條件維持。這讓客服能回答「如果現在確認會怎樣」，伺服器沒有代替顧客確認的寫入方法。

## 讓讀者看到段落從哪裡來

[Catalog](../Sample.Knowledge/src/Sample.Knowledge.Core/Catalog.cs)讀入文件表頭和元件目錄，依章節與表格列切分，重複長表格的標題列。若單行超出預算，作者需要先拆分。每段保留文件 ID、路徑、章節、日期、狀態與適用範圍。標題、節名和原文供向量化，標籤留給篩選器。

## 檢索相關性與規格效力

[DocumentSearchService](../Sample.Knowledge/src/Sample.Knowledge.Core/DocumentSearchService.cs)先依專案、元件及平台限制範圍。元件參數接受別名。預設不含歷史和討論，仍可能回傳提案或發布說明。

1. **詞彙排名。** 中文連續雙字與英數詞依在候選段落中出現的頻率加權，標題命中另給較高權重。先保留有共同詞的段落。
2. **向量排名。** 啟用向量模式時，TEI 用 BGE-M3 產生查詢向量，Qdrant 以 cosine 回傳符合範圍的段落。範例語料很小，允許查到整個候選集合。
3. **融合與文件權威。** 兩路各以 `1/(1+r)` 投票，缺席為零，合計為 `baseScore`。一般查詢且有詞彙命中時，Current 加 `min(0.40, 0.60 × baseScore)`，Released 加 `0.03 × baseScore`，其他不加。指定 project 或開啟 includeHistory 時取消加分，原有篩選仍生效。`authorityAdjustment` 可查加分，`rankScore` 是加分後的排序值，可超過 1。
4. **決定名次。** 先比較是否命中任一完整英數詞，再比較 rankScore。若同分且詞彙首位含完整查詢字串，沿用詞彙名次。否則依向量名次、詞彙名次、穩定段落鍵決定。詞彙模式沒有向量票。排序只協助找到可能適用的來源，提案和歷史文件不能直接支持現行結論。
5. **結果分散。** 在 `topK`（1 到 20）的前 3 個位置優先取不同文件。清單尚有空間時按原排名補回未使用的段落，包括同一份文件的其他章節。若只有兩份文件，從第三筆就可補回。`uniqueDocuments` 為不同文件數，`hits` 為段落。複合問題可先取 5 筆，分項核對。參見[對照實驗](retrieval-experiment.md)。

`band` 描述證據來源與排序。`topScore` 是篩選後候選的最高原始 cosine，`evidenceScore` 則是實際首段的原始 cosine。例如首段為 0.31、另一段為 0.82 時，以 0.31 判斷首段強度。兩者都不能當成正確率。下表依判斷順序排列。

| band | 可觀察的事實 |
|---|---|
| NoMatch | 沒有候選 |
| ReferenceOnly | 這次傳回的文件都不是 Current |
| CheckScope | 有現行文件，但第一筆屬於其他狀態 |
| SemanticOnly | 首筆只有向量命中，缺少文字支持 |
| TextOnly | 首筆只有詞彙命中 |
| Agreement | 同一段在兩路都排第一 |
| Compare | 首筆兩路皆有命中，未同時列第一 |

`scoreBand` 對示範模型使用三個區間，低於 0.60 為 Weak，0.60 至未滿 0.70 為 Moderate，其餘為 Strong。沒有首段向量時是 Unavailable，分數為 null。`termCoverage` 是該段向量輸入涵蓋的不重複查詢詞比例，中文用連續雙字，英數詞整詞比對。

`lowConfidence` 在 NoMatch、ReferenceOnly、CheckScope、SemanticOnly、Compare 一律提醒，強向量也不例外。弱向量一律提醒，中間區間或僅有詞彙時，覆蓋率低於一半也提醒。門檻是合成資料的實驗設定。即使兩路同時第一且沒有警示，也要確認原文能回答每一項，例如乾燥時間無法推算到貨日期。

## 直接讀寫與下游影響

`data_usage(entity="ProofStamp")` 讀取目錄裡明確宣告的讀寫關係。`component_map(component="studio")` 沿 `dependsOn` 的反向走訪，用 visited 避免重複。studio 直接影響 press，另有三個間接下游。直接讀取 ProofStamp 的 help 在元件依賴圖中仍是間接下游。兩個工具回答不同問題，且都依賴人工維護的目錄。

## 一次發布一個完整版本

[索引工作](../Sample.Knowledge/src/Sample.Knowledge.Core/IngestionRunner.cs)採單機單寫入者。每個快取鍵由模型識別（含權重版本和 pooling）、維度及實際向量輸入計算。`Section.Input` 依序組成標題、斜線分隔、節名、換行與段落文字。相同輸入只送一次，文字或標題改動會重算受影響的段落。讀取時驗證鍵、長度、有限非零向量與校驗值。寫入每批成功結果後才處理下一批。查詢文字不進這個快取。即使全部重用，發布變更仍會將全部段落寫入新集合。指向舊集合的檔案保持不動，直到新集合筆數通過核對。

[讀取端](../Sample.Knowledge/src/Sample.Knowledge.Core/VectorStore.cs)核對版本與模型後使用對應集合。Qdrant 只保存向量、段落鍵和篩選欄位，回傳原文來自同版本的記憶體目錄。索引未發布、版本不符時停止向量查詢。集合筆數正確無法單獨證明內容正確，因此還要跑[檢索評測](evaluation.md)。

這項選擇增加了磁碟占用和每次上傳量，適用於這批小語料。舊集合保留，沒有自動清理或跨主機零停機保證。復原步驟見[維護說明](operations.md)。
