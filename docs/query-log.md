# 輕量版查詢紀錄（Query Log）

[文件導覽](README.md) · [Docker 實驗](docker-mcp.md) · [紀錄程式](../Sample.Knowledge/src/Sample.Knowledge/Tools/SearchLog.cs)

**「我要求四筆，為什麼只找到兩份文件？」** 這份紀錄把查詢條件和結果放在同一行，讓維護者可以重現問題。每次 MCP `find_sources` 呼叫寫一筆 JSONL。使用一般文字編輯器即可閱讀，不需要另架資料庫或儀表板。

## 從紙材查詢開始

使用者問「幫我查紙材有哪些材質？」時，AI 可以先用 `paper_catalog` 取得庫存，再讓 `find_sources` 檢索「紙材與油墨配對」。只有後者會進入查詢紀錄。MCP 收到的搜尋詞可能由 AI 改寫，無法據此還原完整對話。

在[完整向量模式](docker-mcp.md)中，用同一個搜尋詞比較以下條件。各列只變更一個條件。

| 查詢 | 條件 | 預期觀察 |
|---|---|---|
| 基準 | `component=stock`，`topK=4` | 回傳四段，來自兩份文件，分別是 [紙材規格](../sample文件/current/paper.md)和[缺紙規則](../sample文件/current/stockout.md) |
| 放寬元件 | 移除基準的 component | 其他元件也成為候選。筆數仍受 topK 限制，注意不同文件數的變化 |
| 縮短清單 | 將基準的 topK 改成 1 | 最多只回一份，不能據此判斷知識庫只剩一份文件 |
| 限定平台 | 基準再加 `platform=shop` | 兩份規格都屬於 workshop，結果為空。先查範圍再決定是否補文件 |

## 哪些欄位值得讀？

| 欄位 | 用途 |
|---|---|
| `timeUtc`、`tool`、`elapsedMs` | UTC 紀錄時間、呼叫工具及檢索耗時。耗時不含寫檔和 AI 回答 |
| `policy`、`query` | 保存政策與允許保留的搜尋詞。預設 query 為 null |
| `topK`、`project`、`component`、`platform`、`includeHistory` | 要求筆數、篩選條件與是否包含歷史。未指定的篩選欄位為 null，未知文字以 [redacted] 取代 |
| `outcome`、`count`、`errorCode` | ok 表示有候選，empty 為零命中，error 表示失敗。失敗時 count 為 null，只記錯誤類別 |
| `mode`、`topScore`、`band`、`lowConfidence` | 查詢模式、最高原始向量分數、[證據提示](architecture.md)與是否建議複查。只有詞彙檢索或沒有向量候選時 topScore 為 null |
| `uniqueDocuments`、`count` | 前者為不同文件數，後者為段落筆數。同文件可出現多次 |
| `scoreBand`、`evidenceScore` | 首段的向量強度與原始分數。無向量時分別為 Unavailable 和 null |
| `documents` | 依回傳順序列出文件 ID、標題、狀態、段落鍵、兩路名次、融合基分、狀態加分、向量分數和詞彙覆蓋率，略過全文 |

看到 `Agreement` 時，代表詞彙和向量選到同一個首位段落。仍要檢查適用範圍與例外。看到 `empty` 時，先檢查篩選條件。若條件正確而同一問題持續失敗，可把問法整理成去識別化測例，加入[檢索回歸集](evaluation.md)。

## 開啟與保存方式

Docker 向量組態預設將摘要存入 `<TIDEPRINT_DATA>/logs/queries.jsonl`。在專案外的環境檔設定 `TIDEPRINT_QUERY_LOG`，再以原來的 Compose 組態重建 MCP 容器。請先確認主機目錄可由容器中的應用程式帳號寫入。

| 值 | 行為 |
|---|---|
| `summary` | 預設保留結果與條件，搜尋詞為 null |
| `titles` | 僅在搜尋詞與目前語料中的文件標題完全相同時保留該詞，供合成案例教學使用 |
| `off` | 停止寫入新紀錄，既有檔案會保留 |

可選用 `TIDEPRINT_LOG_DIR` 指定主機上的獨立目錄，掛載至容器 `/query-logs`。以 .NET 直接執行時，用 `SHOP_QUERY_LOG_DIR` 指定目錄、`SHOP_QUERY_LOG` 指定模式。沒有目錄或使用未知模式就不寫檔。預設詞彙容器沒有掛載紀錄目錄。

```powershell
# 在已設定完整向量組態的終端機內，暫時開啟合成標題範例
$env:TIDEPRINT_QUERY_LOG = 'titles'
docker compose up -d --no-deps --force-recreate --wait mcp
# 完成測試後回到摘要模式
$env:TIDEPRINT_QUERY_LOG = 'summary'
docker compose up -d --no-deps --force-recreate --wait mcp
```

## 讀取最近幾次檢索

在主機的紀錄目錄執行以下 PowerShell 指令。每行是一筆獨立的 JSON，原始檔應留在公開專案外。

```powershell
Get-Content -LiteralPath ./queries.jsonl -Encoding UTF8 -Tail 5 |
    ForEach-Object { $_ | ConvertFrom-Json } |
    Select-Object timeUtc, query, component, platform, topK, count, uniqueDocuments, outcome, band, scoreBand, lowConfidence, elapsedMs
```

若同一問題只在限定平台時出現 `empty`，請先比對命中文件的適用平台。若出現 `error`，請查看 `errorCode`，避免把服務失敗當成文件缺漏。

## 寫入界線

- 不收集帳號、IP、完整對話、回答、訂單明細與例外訊息。一般業務工具、網頁的 HTTP 查詢和離線導覽皆不寫入此檔。工具呼叫若在進入檢索前被協定層拒絕，也不在記錄範圍。
- 摘要仍包含文件名稱及已知範圍值，請限用審閱過的語料。不要把實際紀錄提交到 Git。倘若與知識文件共用網路硬碟，建議將 `knowledge/` 與 `logs/` 設為同層目錄，分開管理權限。只讓索引程序掃描 `knowledge/`，查詢紀錄限維護者讀取。
- 這是單一 MCP 程序的追加式檔案。寫入失敗只警告一次，檢索結果仍會回傳。慢速儲存可能增加等候時間。多個服務實例應分開存檔。沒有背景補送、輪替或自動清除機制。
- 已建置本機 MCP 映像後，執行 `python Sample.Knowledge/tools/test_query_log.py`，會用暫存資料夾與獨立容器驗證篩選、遮蔽、失敗、停用和唯讀目錄。
