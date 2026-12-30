# 六個工作情境，兩種查詢

[回到專案](../README.md) · [工具參數](tools.md) · [文件目錄](../sample文件/README.md) · [Skill 設計原則](skill-runtime-knowledge-principles.md) · [Codex 六題實測](codex-verification.md)

以下用虛構電商資料重現工作中的提問方式。每個情境列出可以核對的證據與需要人判斷的地方。工具呼叫可由既有 MCP 用戶端發出，沒有預設自動執行的代理流程。

想從顧客的問題往回查，可以依下方順序走。題號沿用[實驗指南](docker-mcp.md)，方便比對同一個情境。

## 任務 6 · 客服追查一筆看似矛盾的資料

**「INK-41 已付款，也確認最新版了，為什麼還在等？」**

| 核對順序 | 觀察 | 能排除或確認什麼 |
|---|---|---|
| `order_holds(id="INK-41")` | 沒有個別阻擋 | 不必要求這位顧客再簽一次 |
| `run_trace(run="WAVE-A")` | INK-41、INK-43 共 8 格，INK-42 的 3 格還沒有新版簽樣 | 同一印次中有其他未合格稿件 |
| `find_sources(query="拼版開印門檻")` | 現行門檻為 9 格 | 等待發生在整批層級 |
| `sheet_plan(run="WAVE-A")` | POOLING | 試算與現行條文一致 |

可以說明目前缺一格，無法從這些證據推算何時會湊足。若回覆顧客，僅說明合批條件，避免揭露其他訂單的內容。

## 任務 2 · 企劃梳理流程

**「合寄時，一筆已經能印，另一筆還在等，能先寄嗎？」**

查 [跨印次合寄](../sample文件/current/dispatch.md)，再用 `parcel_plan(parcel="BAG-1")` 核對跨印次的例子。現行作法是整袋等待。外封只計袋內訂單，INK-41 的 5 格與 INK-44 的 8 格相加為 13 格。每封最多 20 格，所以需要一封。印次包含其他袋的訂單，不能拿整批格數估算這一袋。若企劃希望分寄，需要另行定義新條件。可排程也不代表已交寄。

## 任務 1 · 開發前盤點現行規則

**「有 9 格就一定能排印嗎？」**

用 `find_sources` 搜尋「拼版開印門檻」，再查「缺紙」。[開印條件](../sample文件/current/pool.md)要求至少 9 格合格稿件，還要有足夠的整張紙。以 `sheet_plan(run="WAVE-C")` 查反例，13 格需要兩張紙，結果仍為 NO_PAPER。最後回到 [PlanSheet 實作](../Sample.Knowledge/src/Sample.Knowledge.Core/Commerce.cs)確認檢查順序。

## 任務 3 · 交付規格前核對差異

**「新文件寫 7 格，是否要把一般訂單的 9 格門檻改掉？」**

用 `guidebook(name="change-review")` 取得比對步驟，再以 `find_sources` 分別限定 Festival、Lagoon。比對 [展會提案](../sample文件/proposals/trial.md) 與 [一般規格](../sample文件/current/pool.md)。7 格只出現在展會提案，範圍和狀態都不同。需要確認的是適用範圍與生效條件。

## 任務 4 · 追溯一條規則的變更

**「以前有人說滿 6 格就能印，這個說法從哪裡來？」**

用 `find_sources(query="浮標試營運", includeHistory=true)` 找到 [舊規格](../sample文件/history/pool-v1.md)。比對現行文件中的 `supersedes` 關係，能確認兩份文件的先後與狀態。文件日期不足以證明實際部署時刻，若要精確到上線時間，還需要發布紀錄。

## 任務 5 · 修改程式前確認連帶影響

**「換圖後能沿用舊簽樣嗎？改一個判斷就夠了嗎？」**

先查 [版次規則](../sample文件/current/proof.md)，再用 `data_usage(entity="ProofStamp")` 找出校樣、拼版及訂單追蹤的讀寫關係。`component_map(component="studio")` 會另外列出下游的加工與合寄。這是需複查的範圍，不能由依賴關係直接推斷每個元件都得修改。

---

**展示方式**　離線頁提供少量預錄範例。要自由提問或串接上述工具，請依 [啟動步驟](../README.md#本機執行)連線到 MCP Server。
