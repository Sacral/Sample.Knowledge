# 知識分層與維護

[文件導覽](README.md) · 設計規範 · [設計原則](knowledge-platform-design-principles.md) · [發布與復原](operations.md)

## 一條規則改了，要動哪些地方？

假設有人提出「展會批次 7 格即可開印」。先問這是**提案、現行規則，還是需要解釋的舊做法**。把新數字直接放進客服 Skill，會讓一般訂單也沿用這條尚未生效的規則。

| 知識角色 | 放什麼 | 公開版實例 | 變更時怎麼做 |
|---|---|---|---|
| L1 執行知識 | 查詢順序、選工具與停止條件 | [提案核對](../Sample.Knowledge/src/Sample.Knowledge/ai/skills/change-review.md) | 查法變了才改流程 |
| L2 現行規格 | 適用條件、規則、例外與反例 | [一般印次開印門檻](../sample文件/current/pool.md) | 生效時更新正本，核對程式及測例 |
| L3 歷史脈絡 | 舊版、討論、變更前後的差異與理由 | [試營運舊版](../sample文件/history/pool-v1.md) | 保留原有適用情境，補上可追溯的關係 |

訂單快照、元件讀寫及依賴關係另有各自的查詢工具。這三層描述知識用途，無須為每層各建一套向量資料庫。

## 文件狀態決定能用它證明什麼

| 狀態 | 範例 | 可支持的結論 | 預設可被檢索 |
|---|---|---|---|
| `Current` | [pool](../sample文件/current/pool.md) | Lagoon 一般印次至少 9 格，還需紙張足夠 | 是 |
| `Released` | [proof-guide](../sample文件/releases/proof-guide.md) | 校樣頁已並列兩個版次。簽樣效力要回查 [proof](../sample文件/current/proof.md) | 是 |
| `Planned` | [trial](../sample文件/proposals/trial.md) | Festival 曾提出 7 格方案，尚未生效 | 是 |
| `Historical` | [pool-v1](../sample文件/history/pool-v1.md) | Buoy 試營運曾採用 6 格，已被取代 | 否 |
| `Discussion` | [threshold-note](../sample文件/notes/threshold-note.md) | 曾討論午夜 4 格，未採用 | 否 |

`includeHistory=true` 會把歷史與討論納入候選，也會保留其他符合範圍的文件。名次不決定生效狀態。若使用者只問現在，請確認 `Current`、適用範圍及本文條件。若只找到發布說明或提案，回覆「現行規則未確認」，並列出缺少的證據。

## 怎樣判斷兩份文件有沒有衝突？

1. **對齊適用範圍。** 比對平台、專案、元件、對象、前提和有效期間。專案代號不同須再讀本文，不能只看代號推定互斥。
2. **確認兩者的效力。** Festival 的 7 格與 Lagoon 的 9 格是範圍與狀態不同。Buoy 的 6 格則有明確的取代關係。這兩組都能解釋差異。
3. **保留無法判定的差異。** 若相同條件下兩份現行規格互斥，列出雙方的 ID、日期、章節與原文，停止下結論。若文件與實作相違，再附一筆可重現的工具輸入與輸出。
4. **交給維護者核對。** 用 `component_map(component="press")` 找到排印小隊。待確認後修正正本、實作或兩者，補一題能重現差異的測例。此為審閱流程，目前沒有自動裁決機制。

## 如何新增或改版一份文件

以下格式參照 [pool.md](../sample文件/current/pool.md)。新增時請使用新的文件 ID，避免建立第二份 `pool`。

```markdown
---
{"id":"pool","title":"拼版開印門檻","state":"Current","date":"2032-04-08","component":"press","project":"Lagoon","platform":"shop","supersedes":"pool-v1"}
---
# 拼版開印門檻

## 最少幾格才開印
同一印次累積至少 9 格合格稿件，並且整張紙足夠，才可開印。
```

- **表頭**必須是上下各一行 `---`，中間一行 JSON。檔名為 `<id>.md`，ID 使用小寫英文字母、數字與連字號，第一行標題與 `title` 相同。日期使用 `YYYY-MM-DD`。範例時間皆屬虛構故事。
- **本文**按能獨立回答的問題分節。寫清適用條件、結果與例外，再附一個會推翻直覺的案例。例如 WAVE-C 有 13 格卻缺紙。
- **版本**若只是修正文句，保留 ID。若要保留改版前的規則，先為舊版建立獨立的歷史 ID，再由現行文件的 `supersedes` 指向舊 ID。首次發布可省略此欄位。原始討論不足以證明曾經生效。
- **關聯**將主要元件填入 `component`，其他適用元件可在 [目錄](../sample文件/_catalog.json) 的 `sources` 加入文件 ID。索引使用兩者聯集。現行規格可將 PNG 引用寫在段落末尾。每段至多四張，詳見[圖片發布規則](image-retrieval.md)。表頭的 `image` 用於相容舊版校樣 SVG。

## 從提案到發布的審閱清單

- [ ] 確認負責元件、適用情境和生效證據。只有提案時，保留 `Planned`，不動一般印次。
- [ ] 比對同主題的現行文件、較新的發布說明與 [Commerce.cs](../Sample.Knowledge/src/Sample.Knowledge.Core/Commerce.cs)。若要讓不同活動同時套用不同門檻，先確認程式是否能辨認活動。公開版的 `PlanSheet` 目前使用單一門檻。
- [ ] 核對 [Catalog.cs](../Sample.Knowledge/src/Sample.Knowledge.Core/Catalog.cs) 所需欄位、目錄來源與取代方向。人工檢查是否有兩份現行正本、過期敘述或循環取代。
- [ ] 在[題庫](../Sample.Knowledge/Sample.Knowledge.RetrievalEval/golden-set.json)加入現行查詢，再補提案、歷史或不適用範圍的反例。門檻變更另驗邊界與缺紙結果。
- [ ] 依[維護流程](operations.md)執行稽核、評測、發布與重查，核對實際回傳版本及離線展示。審閱完成前，草稿留在語料目錄之外。
