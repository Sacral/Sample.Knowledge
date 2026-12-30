# 潮汐印所｜文件正本

所有日期均使用虛構的 2032 年故事時間。店面販售客製紙卡及單面紙海報。不同顧客的紙卡可共用一張印紙，每筆示範訂單只屬於一個印次和一個合寄袋。海報為獨立輸出品項，目前提供知識查詢和完稿示例。沒有真人資料或物流連線。

- current 記錄現行規格。releases 是上線說明，proposals 是提案。history 和 notes 預設排除。
- 每份 Markdown 的第一段是單行 JSON，前後各有一行三個減號。使用固定 id，編輯內文時保留 id。可選 supersedes 指向舊版。
- _catalog.json 的 sources 使用文件 id，與表頭 component 取聯集。dependsOn 指向上游，reads 和 writes 描述情境中的資料流，並非真實 SQL 操作。
- 編輯後從儲存庫根目錄跑評測。向量模式要重新索引，再重啟讀取端。不要將索引和快取提交到 Git。
- 文件、PNG 和 SVG 都是可信任的範例輸入，不要直接掛載未審查的外部資料夾。

## 尺寸與海報完稿

- [可印尺寸表](current/formats.md)列出名片、A6、A5 和 A4 至 A0 海報。成品尺寸與含出血尺寸分欄，單位均為 mm。
- [海報完稿規格](current/poster.md)附[出血示意圖](assets/poster-bleed.png)。圖中的線條為輔助標註，示意圖不可當成等比例完稿模板。
- A 系列尺寸參考 [Adobe 尺寸表](https://www.adobe.com/uk/creativecloud/design/discover/a0-format.html)。A0 四邊各 3 mm 出血與 10 mm 文字安全距離參考 [Ellerhold 海報完稿指南](https://www.ellerhold.de/en/downloads/posters/data-sheet-a0-poster.pdf)。
- 商品品項、名片尺寸、紙卡安全距離、海報輸出及交件條件屬於這間虛構店的規則。實際送印請先取得承印廠模板。
