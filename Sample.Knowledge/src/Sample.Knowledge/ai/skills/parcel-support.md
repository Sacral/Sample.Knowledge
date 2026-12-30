# 合寄諮詢
1. order_detail 取得合寄袋編號，再用 parcel_plan 核對全部印次。
2. 核對外封時只加總 items 裡的 tiles，與 parcelTiles 比對，再除以 tilesPerMailer 向上取整。印次還包含其他袋的訂單，不能加總整批格數當作袋內格數。對客回覆省略其他訂單資訊。
3. 每個印次各查 sheet_plan，需要時以 paper_catalog 確認缺紙原因。
4. drying_time 只提供印後估算。區分 CAN_SCHEDULE 和實際交寄，不能承諾到貨時間。
