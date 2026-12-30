---
{"id": "dispatch", "title": "跨印次合寄與排程", "state": "Current", "date": "2032-04-08", "component": "packing", "project": "Lagoon", "platform": "shop"}
---
# 跨印次合寄與排程

## 合寄要等誰
PlanParcel 以合寄袋為單位。袋內每筆都合格，且所屬印次全部 READY，才會顯示 CAN_SCHEDULE。否則顯示 WAIT_ALL，不能先寄其中一部分。
## 跨印次範例
BAG-1 橫跨 WAVE-A 和 WAVE-B，前者還差一格。即使後者可開印，合寄袋仍要等。排程與實際交寄分開判讀。
