# 設計原則與實作差距

[文件導覽](README.md) · 實作現況 · [設計原則](knowledge-platform-design-principles.md) · [架構](architecture.md)

這份表用來回答兩個問題。哪些錯誤能由程式擋下？哪些仍要由文件維護者或使用者判斷？所有例子限於公開版的合成資料。

## 先看最容易誤信的三個結果

| 看到的結果 | 可以成立的說法 | 還要查什麼 |
|---|---|---|
| 展會文件比較新，寫 7 格 | 有一份較新的展會提案 | 比對 `project`、`state` 和本文。只找到 `Planned` 時，無法確認一般訂單的現行門檻 |
| `ProofStamp` 的讀取者只有 press、help | 目錄宣告這兩個元件直接讀資料 | 再查 `component_map`，檢查傳遞影響。finish 與 packing 可能受影響，但沒有宣告直接讀取 |
| 試算顯示 `READY` | 假設條件成立時，這個印次符合開印條件 | 重查原始印次與簽樣。不能由試算推論已確認、已開印或已出貨 |

## 已有保護與尚需人工核對的地方

| 風險 | 目前可驗證的行為 | 限制與處理方式 |
|---|---|---|
| 舊規格誤用 | [範圍篩選](../Sample.Knowledge/src/Sample.Knowledge.Core/DocumentSearchService.cs)預設排除歷史和討論 | 仍可召回提案及上線說明。回答現行問題須核對適用的 `Current` 原文 |
| 規格過期或衝突 | [目錄載入](../Sample.Knowledge/src/Sample.Knowledge.Core/Catalog.cs)檢查 ID、狀態及取代目標是否存在 | 沒有自動判定時效、語意衝突或完整版本鏈的機制。新提案、發布或程式異動時依[審閱清單](knowledge-layer-definition.md)複查 |
| 元件關係漏列 | [稽核](../Sample.Knowledge/tools/audit.py)核對來源和宣告的方法，[檢查案例](../Sample.Knowledge/Sample.Knowledge.RetrievalEval/Checks.cs)驗證下游走訪 | `reads`、`writes` 和 `dependsOn` 靠人工維護。程式變更時由元件負責者對照方法與目錄 |
| 檢索結果被過度解讀 | 有來源、章節、詞彙名次及向量名次，且可查[首位失敗案例](evaluation.md) | 兩路相同也不保證正確。缺少文字證據時縮小範圍、回查資料或追問，缺少依據時保留未確認 |
| 內容更新中斷 | [索引工作](../Sample.Knowledge/src/Sample.Knowledge.Core/IngestionRunner.cs)先建獨立集合、核對段落總數，確認後才切換，遺失文件 ID 會停止發布 | 以單機、單寫入者為前提。舊版集合與快取會占用磁碟，切換後舊服務可能因版本不同而拒絕讀取，依[復原步驟](operations.md)重跑並驗證 |
| AI 跳過必要步驟 | [四份 Skill](../Sample.Knowledge/src/Sample.Knowledge/ai/skills)提供查詢指引，[單次驗證](codex-verification.md)可檢查實例 | 用戶端決定執行順序。換模型或改流程後再檢查引用、試算和證據不足時的回覆 |
| 權限與資料外流 | [本機組態](../compose.yaml)限制主機連接埠，工具只查詢合成資料 | 沒有使用者身分或逐筆資料授權。保持本機使用，勿放入真實訂單、私人附件或連線憑證。外部 AI 可能收到工具結果 |

## 下一輪驗證建議

以下尚未列入公開版的自動驗收。

- **語意衝突。** 在隔離測試資料中，讓兩份同範圍現行規格對同一批次給出不同門檻。預期能列出兩段證據並停止下結論。
- **界外問題。** 單次 Codex 實測已核對到貨問題。若要自動回歸，可問「INK-41 明天幾點到貨？」即使找到合寄或乾燥規則，也不能承諾送達時間。現有四題空結果測試只涵蓋範圍篩選。
- **時效落差。** 在隔離資料中加入較新的發布說明，保留較舊的現行規格。先比對是否涉及同一項判斷，再交給負責者核對。單純更新畫面提示無須改動簽樣規則。
