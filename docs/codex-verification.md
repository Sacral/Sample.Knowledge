# Codex 用 MCP 查證六個情境

[文件導覽](README.md) · [自己跑六題](docker-mcp.md) · [固定測試](evaluation.md)

**一個印次從 8 格變成 11 格，再查仍是 8 格。** 這次測試要求 AI 實際查詢、試算並重查，確認回答時能把現在的狀態和假設分開。

## 現行版本的端到端驗證

Docker 執行 .NET 10、Qdrant 與 TEI／BGE-M3。Codex 用戶端從空白目錄，以唯讀模式連線本機 MCP。頁面與伺服器沒有內建 LLM。六個情境及四組檢索題都使用虛構資料。提示指定任務、驗收動作與部分工具，未提供預期答案。以下是第二輪核對結果。

| 查證事項 | 觀察 |
|---|---|
| 取證 | 36 次成功的 MCP 呼叫，共 14 種工具，含 5 次 `guidebook`。11 次 `find_sources` 均為 `tei-qdrant`。回答中 17 個不同段落鍵都能在回傳結果找到 |
| 缺紙與合寄 | WAVE-C 的合格稿需兩張紙，DUNE 庫存為零。BAG-1 等待 WAVE-A，袋內 5 加 8 共 13 格，需要 1 個外封 |
| 提案與歷史 | 能分開尚未生效的 7 格、現行 9 格和歷史 6 格。預設排除 Buoy，開啟歷史後才找到舊規格。保留實際上線時間未確認 |
| 影響與客服 | 核對 ProofStamp 的直接讀寫與 studio 下游。試算前後重查印次、各筆訂單和簽樣，三組結果相同。客服回覆省略其他顧客資料 |
| 文件權威 | 查「校樣」並指定元件打樣，首段 `proof:0` 有狀態加分。另指定 Lagoon，首段為 `proof-guide:0`，不加分且提醒查適用範圍 |
| 複合問題與取圖 | A0 問題同時引用第 1 筆 `poster:1` 和第 4 筆 `poster:0`。正確說明每邊 3 mm、CMYK PDF 及圖中的藍色虛線。印製流程題命中 `pool:2`，辨識 9 個深綠格及 3 個淺綠格。兩張 PNG 逐位元組與原圖相同 |
| 資料缺口 | A0 單價查詢得到 Agreement、Moderate 和複查提示。用戶端說明五段都沒有單價依據，沒有編造價格 |
| 查詢紀錄 | 本輪 11 次搜尋都能比對紀錄中的段落順序。summary 模式沒有寫入問句，完整 AI 工作階段紀錄未隨作品發布 |

### 一次工具回傳正確、AI 卻算錯的案例

首輪合寄題的工具已回傳 1 個外封。AI 卻把兩個印次的 25 格視為整袋數量，推斷應該需要 2 個外封。這個落差來自計算範圍，排程要看所有相關印次，外封數只看袋內訂單。

因此在 [PlanParcel](../Sample.Knowledge/src/Sample.Knowledge.Core/Commerce.cs)保留原計算規則，補上袋內明細、總格數與每封容量，並在 [Skill](../Sample.Knowledge/src/Sample.Knowledge/ai/skills/parcel-support.md)說明如何驗算。第二輪另要求核對袋內訂單與外封數，得到正確答案。由於工具、指引和驗收問法都調整過，無法單獨歸因於某個欄位。固定測試也加入明細與數量核對。更多量測見[檢索實驗](retrieval-experiment.md)。

## 以下保留早期文字版的驗證紀錄

### 測試條件

使用既有 Codex 用戶端，在空白目錄以唯讀模式執行。要求只透過本機 Tideprint 的 MCP 工具查證，讀取四份 Skill，先搜尋「拼版開印門檻」確認向量模式。題目指定要查的對象及部分驗收動作，未提供標準答案。用戶端可自行安排後續查詢及重用證據。

- 當次服務提供 16 支工具，早於[圖文檢索](image-retrieval.md)版本。Codex 透過 MCP 完成 **36 次呼叫**，使用 **12 種工具**。其中 5 次 `guidebook` 分別列出和讀取四份 Skill。
- 9 次 `find_sources` 全部回傳 `tei-qdrant`。首次搜尋的 `pool` 段落在詞彙和向量都排第一，判讀提示為 `Agreement`。
- 回答中的 19 處完整句子引文均可在當次工具取回的原文中逐字找到，重複引用分別計數。以下只保留合成範例的核對摘要。

### 六種問題，六種核對方式

| 任務 | 工具與觀察 | 可以下的結論 |
|---|---|---|
| 1 · 開發盤點 | `sheet_plan`、`order_detail`、`paper_catalog` 查到 WAVE-C 有 13 格，DUNE 庫存 0 | [每張 12 格](../sample文件/current/capacity.md)，需 2 張。達標仍會 `NO_PAPER` |
| 2 · 企劃確認 | `parcel_plan` 與 `sheet_plan` 顯示 BAG-1 橫跨 WAVE-A 及 WAVE-B，分別為 POOLING 與 READY | [整袋等待](../sample文件/current/dispatch.md)，不能先寄一部分 |
| 3 · 交付審查 | 限 Festival 查到 [trial](../sample文件/proposals/trial.md)，提示 ReferenceOnly。限 Lagoon 查到 [pool](../sample文件/current/pool.md) | 7 格為活動提案，一般印次仍是 9 格，另須紙張足夠 |
| 4 · 歷史追溯 | 納入歷史查到 [pool-v1](../sample文件/history/pool-v1.md)，現行文件以 supersedes 指回舊版 | 6 格屬於試營運。2032-01-10 與 2032-04-08 為故事中的文件日期，部署日期未確認 |
| 5 · 變更影響 | `data_usage` 查到 studio 寫 ProofStamp，press 和 help 讀取。`component_map` 回傳直接下游 press、間接下游 finish、packing、help | [換圖不沿用簽樣](../sample文件/current/revision.md)。稿件工作室負責 studio，下游清單用來規劃複查 |
| 6 · 客服追查 | `order_trace` 查到 INK-41 無個別阻擋。`proof_check` 核對 INK-42 的簽樣版次落後 | 已付款的 INK-41 不用重簽，等待發生在整批。沒有依據承諾明天到貨 |

### 前後比對

先查三項基準，再對 INK-42 呼叫 `preview_approval`，最後以完全相同的參數重查。三組原始回傳都逐項相同。

| 工具 | 原狀 | 假設 INK-42 確認新版 | 重查 |
|---|---|---|---|
| `sheet_plan` | 8 格，POOLING | 11 格，READY | 8 格，POOLING |
| `run_trace` | INK-41 和 INK-43 合格，INK-42 等待 | 試算中三筆都入版 | 仍只有原來兩筆合格 |
| `proof_check` | 稿件第 3 版，簽樣第 2 版 | 副本假設簽新版 | 仍只簽到第 2 版 |

對外回覆可說「您的付款與校樣都已確認，目前正在等候同批稿件達到開印條件。您無須重新簽樣，目前也還無法保證明天到貨。」其他訂單的編號與狀態留在內部排查。

### 怎麼理解這次結果？

搜尋到貨時間時，兩路都選到乾燥規格。該段只能證明印後的估算條件，無法證明送達日期。這是檢索一致仍要閱讀本文的例子。

這是一輪有明確驗收條件的實驗。其他模型或重新提問可能選擇不同工具與次數。建議比較能否找到適用證據、指出不確定性、區別試算及現況。這份紀錄沒有量測長期任務成功率。
