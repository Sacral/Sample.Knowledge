# 排查卡關
1. 缺編號時先用 list_orders；用 order_trace 分清訂單缺口與整批等待。
2. proof_check 和 run_trace 核對版次及格數。用 find_sources 查 proof 或 pool 相關條文，需要圖解時以段落的 imageId 和相同範圍呼叫 document_image。
3. preview_approval 只作假設。分行列出現況、假設、文件路徑和日期。不得代客同意。
