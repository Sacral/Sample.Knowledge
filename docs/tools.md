# MCP 操作手冊

[文件導覽](README.md) · [Skill 設計原則](skill-runtime-knowledge-principles.md) · [六個應用情境](cases.md)

[17 支工具的實作](../Sample.Knowledge/src/Sample.Knowledge/Tools/AiSkillTools.cs)均宣告唯讀。先呼叫 `guidebook()`，再以 `guidebook(name="order-triage")` 取得一份工作流程。訂單、印次和合寄袋編號使用原字串。

| 工具 | 參數 | 回答的問題 |
|---|---|---|
| guidebook | 可選 name | 省略時列出全部 Skill，指定後回傳流程內容 |
| find_sources | query，可選 topK、project、component、platform、includeHistory | 哪些文件與問題有關？前三筆優先不同文件，再補同文件其他段落。核對 [分帶與警示](architecture.md) |
| document_image | imageId，可選 project、component、platform | 依現行段落的引用取回 PNG 及圖說，詳見[圖文檢索](image-retrieval.md) |
| proof_diagram | documentId | 讀取文件附帶的 SVG 示意圖，例如 proof |
| component_map | 可選 component | 省略時列出元件。指定後取得 component（含 owner 與 dependsOn）、direct（直接下游）、affected（起點和全部下游） |
| data_usage | entity | 哪些元件直接讀寫指定實體或宣告指定方法？ |
| paper_catalog | 無 | 可用紙材、顏色及張數 |
| list_orders | 無 | 哪些訂單可供展示 |
| order_detail | id | 一筆訂單的原始快照 |
| proof_check | id | 簽樣是否符合當前稿件 |
| order_holds | id | 缺少哪些個別條件 |
| sheet_plan | run | 合格格數、張數、空格和開印決策 |
| preview_approval | id | 若確認新版，整批會怎樣 |
| drying_time | id | 印完之後要等幾分鐘 |
| parcel_plan | parcel | 哪些印次合寄、需要哪些包材？items 列出袋內訂單格數，parcelTiles 除以 tilesPerMailer 向上取整得到 mailers |
| order_trace | id | 訂單、整批、合寄與參考文件 |
| run_trace | run | 整批中誰已合格、誰還在等待 |

## 三個練習題

- INK-41 自己沒有缺件，為什麼還不能印？用 order_trace 和 run_trace 區分個人與整批條件。
- 若改成允許先印後簽，哪些流程要一起測試？用 component_map 查 studio，再以 data_usage 查 ProofStamp。
- 展會提案的七格可以套到今天的訂單嗎？用 guidebook 讀 change-review，分別查 Festival 和 Lagoon，比對來源及狀態。
