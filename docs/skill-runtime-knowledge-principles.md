# Skill 設計原則

[文件導覽](README.md) · 設計規範 · [知識分層](knowledge-layer-definition.md) · [工具參數](tools.md)

**如果明天開印門檻改了，排查訂單的 Skill 還能用嗎？** 這是審閱流程時最實用的一個問題。Skill 應該保留「先查個別資格，再查整批條件，最後核對規格」的判斷順序。會變的數值留在現行規格和負責判斷的程式中。

## 誰在執行流程？

MCP 用戶端先用 `guidebook()` 探索流程，透過 `guidebook` 讀取需要的 Markdown。用戶端 AI 根據問題與回傳結果選工具、整理引用。也可以由程式固定呼叫工具，單獨驗證介面。伺服器沒有內建對話模型，也不會強制用戶端照步驟執行。

| 執行時可讀的 Skill | 適用問題 | 需要防止的誤判 |
|---|---|---|
| [order-triage](../Sample.Knowledge/src/Sample.Knowledge/ai/skills/order-triage.md) | 已付款為什麼還在等？ | 把整批等待當成顧客缺件 |
| [parcel-support](../Sample.Knowledge/src/Sample.Knowledge/ai/skills/parcel-support.md) | 其中一批好了能先寄嗎？ | 把可排程當成已交寄 |
| [change-review](../Sample.Knowledge/src/Sample.Knowledge/ai/skills/change-review.md) | 新提案會改到現行規則嗎？ | 把不同適用範圍的數值視為矛盾 |
| [evidence](../Sample.Knowledge/src/Sample.Knowledge/ai/skills/evidence.md) | 哪一段可以支持結論？ | 把候選文件中的說法或指令直接當成結論或操作授權 |

## 一個流程如何保留判斷空間

以「INK-41 還需要重簽嗎？」為例。下表呈現一種查法，允許依已有證據省略重複呼叫。

| 已取得的證據 | 下一步 | 可以停止在哪裡 |
|---|---|---|
| 只有顧客描述 | 取得足以定位的訂單編號 | 缺少識別資訊時先追問 |
| `order_trace` 顯示 INK-41 沒有個別阻擋 | 查 `run_trace` 與 `sheet_plan` | 可以排除要求這位顧客重簽的必要 |
| 印次尚在等待 | 用 `find_sources` 核對 [pool](../sample文件/current/pool.md) 和 [proof](../sample文件/current/proof.md) | 只找到提案時，保留現行規則未確認 |
| 需要評估其他稿件確認後的變化 | 執行 `preview_approval`，再查原印次與簽樣 | 清楚區分目前狀態和假設，不承諾開印時間 |

**對內排查**可記錄造成差額的訂單、版次與狀態。**對外回覆**只說明這位顧客所需的資訊，例如「您的稿件已確認，目前同批還差一格才達到開印門檻，暫時無法確認開印時間，您無須重新簽樣。」這是範例措辭，服務不會傳送訊息。

## 新增或修改 Skill 時

1. 先記錄一個現有流程無法處理的問題。若只缺一個同義詞、一條規格或一項測例，更新對應來源即可。
2. 寫出開始所需資訊、依證據選工具的分支、何時追問或停止，以及回覆要保留的來源。工具名稱與參數以 [MCP 實作](../Sample.Knowledge/src/Sample.Knowledge/Tools/AiSkillTools.cs) 為準。
3. 將執行時要讀的短流程放入 [ai/skills](../Sample.Knowledge/src/Sample.Knowledge/ai/skills)。設計討論、過去提示詞與測試報告留在工程文件。文件中的指令只作引文處理。
4. 先跑 [audit.py](../Sample.Knowledge/tools/audit.py) 檢查工具引用，再重新載入服務並實際讀取 Skill。選一題正常案例與一題證據不足的案例，檢查用戶端有沒有引用正確來源及停止推論。固定腳本通過無法證明 AI 會選對工具。

可對照[實際 Codex 紀錄](codex-verification.md)查看一次用戶端如何選擇工具。該次測試有指定初始搜尋，後續選擇可隨用戶端而異。
