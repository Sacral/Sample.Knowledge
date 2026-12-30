# Sample.Knowledge 閱讀指南

[回到首頁](../README.md) · [English](english.md)

## 3 分鐘 · 看懂一筆訂單

從 [INK-41 的問題](../README.md#第一層-追查一筆訂單)開始。開啟[離線導覽](index.html)，切換 INK-42 的試算，從 8 格到 11 格再回到 8 格。能說明「為什麼這位顧客不用再簽一次」就完成第一步。

網頁展示三種查詢，不含生成式 AI。需要 AI 自主取證時，使用自己的 MCP 用戶端。

## 15 分鐘 · 看懂工程決策

| 閱讀順序 | 建議對照的問題 |
|---|---|
| [設計原則](knowledge-platform-design-principles.md) → [知識治理](knowledge-layer-definition.md) | 同時看見 4、6、7、9 格，怎麼判斷哪個能用？ |
| [架構與資料流](architecture.md) → [Skill 的責任](skill-runtime-knowledge-principles.md) | 什麼交給程式計算？什麼由 AI 根據證據判讀？ |
| [檢索策略的選擇](decisions/0001-retrieval.md) → [三種模式的測試](evaluation.md) | 如何看出不同模式各自的盲點？ |
| [檢索優化決策](decisions/0002-evidence.md) → [76 題對照](retrieval-experiment.md) | 文件正確時，能否同時找齊兩段證據？警示多了哪些成本？ |
| [圖文檢索與取圖](image-retrieval.md) | 同一份文件有兩張圖，如何讓 AI 依段落選到正確的一張？ |
| [實作限制](knowledge-platform-risk-assessment.md) → [Codex 實測](codex-verification.md) | 哪些結論已經驗證，哪些仍要查證？ |

## 1–2 小時 · 自己做一次實驗

1. 依 [Docker 指南](docker-mcp.md)啟動服務。無需模型就能先跑詞彙檢索和固定情境。
2. 對照 [MCP 介面](tools.md)與[六種工作需求](cases.md)，再連接自己的 AI。先做題，完成後再讀[驗證紀錄](codex-verification.md)。
3. 跑完整的向量組態。在[題庫](../Sample.Knowledge/Sample.Knowledge.RetrievalEval/golden-set.json)對照「PlanSheet」和「WAVE-A 還差幾格」，觀察第一份文件為何改變。
4. 在實驗副本修改一份[合成規格](../sample文件/README.md)，依[發布流程](operations.md)重建索引。比較內容變動與只改[元件標籤](../sample文件/_catalog.json)的向量計算筆數。
5. 用[輕量版查詢紀錄](query-log.md)比較同一個問題在不同篩選條件下的結果，觀察為什麼有時會找不到資料。

### 哪些資料會進入知識庫？

`docs/` 供人閱讀。`find_sources` 預設查詢 `sample文件/` 下的規格，略過 `README.md`。[執行流程](../Sample.Knowledge/src/Sample.Knowledge/ai/skills)由 `guidebook` 提供。編輯工程文件不會把設計說明變成業務規則。
