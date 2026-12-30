# 發布與維護

[文件導覽](README.md) · [規格格式與改版清單](knowledge-layer-definition.md) · [Skill 維護](skill-runtime-knowledge-principles.md) · [完整 Docker 模式](docker-mcp.md)

## 先確認要更新的內容

| 修改位置 | 套用方式 |
|---|---|
| `docs/*.md` 或專案 README | 更新工程文件與連結，無須重建索引 |
| `sample文件` 的規格或元件目錄 | 先驗證來源。向量模式執行索引更新，兩種模式都要重新載入服務 |
| `ai/skills` | 重新建置並載入服務，確認 `guidebook()` 和 `guidebook` 的實際輸出 |
| 影響預錄回應的內容 | 重新匯出離線展示並審閱差異 |

下方向量指令適用於本機 .NET 程式搭配容器化 TEI 和 Qdrant。若 MCP 也在容器中，請使用 [Docker 指南](docker-mcp.md)的完整組態，避免混用索引目錄與資料庫。

## 向量快取升級

新版把快取放在 `SHOP_STATE/inputs-v1`。舊版 `articles` 保留供回復，兩者不混用。原索引若相符仍可讀，無異動且點數正確時 ingest 直接結束。首次使用新快取的發布會完整計算一次。需要預熱或修復快取時，先確認模型就緒，在向量模式執行 `docker compose run --rm --no-deps ingest --rebuild`，再跑一次一般 ingest 確認 `published=false`。重建會發布新集合，仍重用已驗證的快取。避免與大量查詢同時進行。

每批最多兩個不同輸入，與範例 CPU 服務的批次設定一致。批次成功後逐筆暫存再替換。重試會使用先前已寫好的有效檔，損壞的項目單獨重算。移動路徑、改標籤或單換圖檔且文字不變時可重用。變更模型、pooling、維度或向量前處理時應更新模型識別。快取與向量資料庫限可信任目錄，校驗值用來檢查意外損壞。所有資料留在專案外。

## 文件工作流

1. 在獨立分支修改 `sample文件`。先更新現行規格，保留原有文件 ID。要保留舊版時，建立獨立歷史文件並用 supersedes 指向它。
2. 檢查目錄中的來源、別名、上下游與讀寫關係。補一題以往會答錯的問句。規則也存在程式時一起更新單元檢查。
3. 依 [評測說明](evaluation.md) 建置與測試。啟動詞彙模式的本機伺服器後執行 `python Sample.Knowledge/tools/export_demo.py`。審閱 `docs/index.html` 的差異，它包含預錄的全文摘錄。更新畫面時另換預覽圖。
4. 提交前檢查實際檔案清單、版本差異與公開權限。GitHub Actions 會驗目錄、建置、測試、逐支呼叫工具並比對離線快照。CI 不會部署或推送檔案。

若要整理自有 TXT、Markdown 或文字型 PDF，可在本機用 `dotnet run --project Sample.Knowledge/Sample.Knowledge.Ingestion -- --draft example.pdf` 印出草稿。掃描頁要另作 OCR。審閱後整理成有表頭的 Markdown 才會進入索引。請勿在共用 CI 日誌執行含敏感文字的草稿轉換。

## 圖片發布

參考[圖文檢索設計](image-retrieval.md)加入 PNG。發布時一併檢查圖片引用及內容摘要。離線頁會嵌入已審閱的搜尋結果引用的 PNG，匯出前須同時審閱文字與可見圖像。完整組態只讓索引工作寫入圖片目錄。

## 查詢紀錄

[輕量版查詢紀錄](query-log.md)只涵蓋 MCP 文件檢索。完整 Docker 組態預設在專案外存摘要。服務只需讀取文件與索引，查詢紀錄使用獨立可寫目錄。

## 離線檔與發布檢查

[匯出程式](../Sample.Knowledge/tools/export_demo.py)只接受本機詞彙模式。它收集概況、7 筆訂單、7 份影響分析及 18 組搜尋結果（9 種問句，各含兩種歷史範圍），對排序後的 JSON 計算摘要。只有與已審閱版本相符的回應可以覆蓋 `docs/index.html`。額外欄位或文字的改變會停止匯出。

若合成資料有意變更，請在本機逐項對照 `/api/overview`、`/api/trace/{id}`、`/api/impact/{component}`、`/api/search` 與來源。確認內容和欄位均可公開後，才把新摘要寫入匯出程式、重新執行並檢查 HTML 差異。摘要只能辨認變動，無法證明資料可公開。

從專案根目錄使用 Python 3.10 以上及 Git，執行以下兩項檢查。

```sh
python Sample.Knowledge/tools/audit.py
python Sample.Knowledge/tools/test_publication.py
```

實際環境檔、模型、索引和執行紀錄放在專案外。忽略規則及字串掃描無法判斷所有機密，送出前仍需逐檔檢閱。

## 選用向量模式

需要 Docker、足夠記憶體與模型下載空間，首次會取用外部映像及模型。從根目錄開 PowerShell，先完成一般建置。環境變數僅設在同一個工作階段。

```powershell
$env:QDRANT_API_KEY = [Guid]::NewGuid().ToString('N')
$env:SHOP_MODE = 'vector'
docker compose -f Sample.Knowledge/docker-compose.knowledge.yml up -d
docker compose -f Sample.Knowledge/docker-compose.knowledge.yml logs -f tei
```

等模型就緒後按 Ctrl+C 離開日誌。在同一個終端機執行下列指令。首次安裝、模型變更或容器儲存體重置時用 `--rebuild`。一般更新省略這個選項。

```powershell
dotnet run --no-build --project Sample.Knowledge/Sample.Knowledge.Ingestion -- --rebuild
dotnet run --no-build --project Sample.Knowledge/Sample.Knowledge.RetrievalEval
dotnet run --no-build --project Sample.Knowledge/src/Sample.Knowledge
```

按 Ctrl+C 停止展示。使用 `docker compose -f Sample.Knowledge/docker-compose.knowledge.yml down` 停止服務並保留 volumes。回到本機模式設定 `$env:SHOP_MODE='local'`。重新產生金鑰時必須同步重建容器設定。

| 參數 | 預設 | 操作注意 |
|---|---|---|
| SHOP_DOCS | 向上尋找 sample文件 | 只讀經審查的目錄 |
| SHOP_STATE | 工作目錄下的 .state | 同一份語料和 Qdrant 實例共用一個狀態目錄，切換實例需換目錄 |
| SHOP_MODEL、SHOP_DIM | BAAI/bge-m3@demo、1024 | 用於集合及快取隔離。更換權重也要更新識別值，並另外改 Compose 模型參數 |
| TEI_URL、QDRANT_URL | 127.0.0.1 的 8081、6333 | 預設只用本機，指向外部端點會傳輸查詢與文件內容 |

## 索引發布與復原

1. 先確認模型、維度與來源。全容器模式使用 `<TIDEPRINT_DATA>/index/editions`，本機 .NET 模式預設放在 `.state`。兩者分開管理。
2. 首次建立新集合。後續若來源、模型與集合筆數均吻合，略過發布。若有任何文件 ID 消失，工作會停止，只有確認預定移除並修正引用後才加 `--allow-removal`。
3. 有變更時先完成精確輸入向量快取，再把整批段落放入新的 Qdrant 集合，核對筆數後以檔案替換更新 `active.json`。如果寫入中斷，先查來源、模型及磁碟容量，再用原設定重跑。失敗的發布不會更新指向。新的服務若載入不同來源版本，會拒絕使用不相符的集合。
4. 成功後重啟 MCP，執行評測及六題。若必須回復更早的規格，還原相符的文件與元件目錄後重新發布。避免手動編輯版本指向。舊集合、未完成集合與快取都會占空間，範例不會自動刪除它們。

**公開靜態頁**　若自行啟用 GitHub Pages，可用預設分支的 /docs 作為來源。`index.html` 是單檔展示，不連本機 API。請勿把未授權的 MCP 服務暴露到公網。
