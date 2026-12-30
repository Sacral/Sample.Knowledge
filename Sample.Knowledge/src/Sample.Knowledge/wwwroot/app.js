"use strict";
const el = id => document.getElementById(id);
const node = (tag, text, className="") => {
  const n = document.createElement(tag);
  n.textContent = text;
  n.className = className;
  return n;
};
const savedImages = {};
let overview, snapshot, preview = false, seq = 0;
const fail = () => el("error").textContent = "資料暫時無法讀取，請確認服務和索引狀態。";
async function get(path) {
  const res = await fetch("/api/" + path);
  if (!res.ok) throw Error("Unavailable");
  return res.json();
}
async function loadOrder() {
  const id = el("order").value;
  const result = await get("trace/" + encodeURIComponent(id));
  if (id !== el("order").value) return;
  snapshot = result;
  preview = false;
  draw();
}
function draw() {
  const o = snapshot.now, plan = preview ? snapshot.preview : o.batch;
  const signed = preview || o.approved === o.revision;
  el("job").textContent = o.id;
  el("run").textContent = plan.run + (preview ? " · 試算" : " · 現況");
  el("count").textContent = plan.readyTiles;
  el("status").textContent = plan.decision;
  el("paper").textContent = "預計 " + plan.sheets + " 張 / 空 " + plan.blankTiles + " 格";
  el("tiles").replaceChildren();
  for (let i=0; i<12*plan.sheets; i++) {
    const kind = i >= plan.readyTiles ? "empty" : i >= o.batch.readyTiles ? "new" : "";
    el("tiles").append(node("span",String(i+1).padStart(2,"0"),"tile " + kind));
  }
  el("steps").replaceChildren();
  function step(label,value,ok) {
    const line = node("div","","step");
    line.append(node("span",label),node("strong",value,ok ? "" : "hold"));
    el("steps").append(line);
  }
  step("付款",o.paid ? "完成" : "等待付款",o.paid);
  step("稿件 v"+o.revision,"已確認 v"+(preview ? o.revision : o.approved),signed);
  const ready = plan.decision === "READY";
  step("印次",ready ? "可以安排" : plan.decision === "NO_PAPER" ? "缺紙，整批等待" : "未達開印門檻",ready);
  step("原合寄袋 · "+o.parcel.parcel,o.parcel.decision === "WAIT_ALL" ? "等待中" : "可排程",o.parcel.decision !== "WAIT_ALL");
  el("preview").disabled = o.revision === o.approved;
  el("preview").setAttribute("aria-pressed", String(preview));
  el("preview").textContent = preview ? "← 返回訂單現況" : o.revision === o.approved ? "已確認最新版" : "試算確認新版後的結果 →";
  el("explain").textContent = preview ? "只重算印次，合寄袋仍顯示原始狀態。沒有更改訂單。" :
    !signed ? "舊版簽樣無法沿用。試算顧客確認後，看看整批會有什麼變化。" : "整批達標也要核對每筆訂單的付款及簽樣。";
}
// Render plain Markdown tables as text nodes. Knowledge documents never supply HTML.
function sourceBody(text) {
  const lines = text.split("\n");
  if (!lines[0].startsWith("|") || !/^\|[ :|\-]+\|$/.test(lines[1] ?? "")) return node("p",text);
  const wrap = node("div","","spec-table");
  const table = node("table","");
  wrap.append(table);
  let index = 0;
  for (; index < lines.length && lines[index].startsWith("|"); index++) {
    if (index === 1) continue;
    const row = node("tr","");
    for (const value of lines[index].split("|").slice(1,-1))
      row.append(node(index === 0 ? "th" : "td",value.trim()));
    table.append(row);
  }
  if (index < lines.length) wrap.append(node("p",lines.slice(index).join("\n")));
  return wrap;
}
async function search() {
  const id = ++seq;
  el("signal").textContent = "查證中…";
  el("hits").replaceChildren();
  const result = await get("search?" + new URLSearchParams({q:el("q").value,history:el("history").checked}));
  if (seq !== id) return;
  el("signal").textContent = result.uniqueDocuments + " 份文件 · " + result.hits.length + " 段 · " + (result.evidenceScore == null ? "無向量分數" : "首段 " + result.evidenceScore.toFixed(3) + " (" + result.scoreBand + ")") + " · " + result.guidance;
  result.hits.forEach((hit,i) => {
    const s = hit.source;
    const d = node("details","");
    d.open = i===0;
    d.append(node("summary",s.meta.title+" ／ "+s.heading),
      node("small",s.meta.state+" · "+s.meta.date+" · "+s.path+" · "+(hit.identifierMatch ? "代號相符 · " : "")+"詞彙 #"+(hit.textRank ?? "—")+" · 向量 #"+(hit.vectorRank ?? "—")+(hit.authorityAdjustment ? " · 狀態加分 +" + hit.authorityAdjustment.toFixed(3) : ""),"meta"),
      sourceBody(s.text));
    for (const ref of s.images ?? []) {
      const png = savedImages[ref.sha256];
      if (!png) {
        d.append(node("p","附圖 · "+ref.alt+"。透過 MCP 的 document_image 取圖，ID 為 "+ref.imageId,"meta"));
        continue;
      }
      const figure = node("details","","figure");
      figure.append(node("summary","查看附圖 · "+ref.alt));
      figure.addEventListener("toggle", () => {
        if (!figure.open || figure.querySelector("img")) return;
        const img = new Image();
        img.alt = ref.alt;
        img.src = "data:image/png;base64," + png;
        figure.append(img, node("small","離線預錄 · "+s.key+" · "+ref.imageId,"meta"));
      });
      d.append(figure);
    }
    el("hits").append(d);
  });
}
async function graph() {
  const start = el("component").value;
  const ids = await get("impact/" + encodeURIComponent(start));
  if (start !== el("component").value) return;
  el("graph").replaceChildren(...overview.components.map(c =>
    node("span", c.title, "node " + (c.id === start ? "start" : ids.includes(c.id) ? "active" : ""))));
  const c = overview.components.find(x => x.id === start);
  el("detail").textContent = c.owner + " · 下游 " + (ids.length-1) + " 個元件（淺綠） · 讀取 " + c.reads.join("、") + " · 寫入 " + (c.writes.join("、") || "無");
}
async function init() {
  overview = await get("overview");
  el("version").textContent = "V2 / " + overview.mode + " / " + overview.documents + " DOCS";
  overview.orders.forEach(o => el("order").add(new Option(o.id,o.id)));
  overview.components.forEach(c => el("component").add(new Option(c.title,c.id)));
  el("order").value = "INK-42";
  el("order").onchange = () => loadOrder().catch(fail);
  el("preview").onclick = () => { preview = !preview; draw(); };
  el("component").onchange = () => graph().catch(fail);
  document.querySelector("form").onsubmit = e => {e.preventDefault(); search().catch(fail);};
  el("history").onchange = () => search().catch(fail);
  document.querySelectorAll(".chips button").forEach(b => b.onclick = () => {
    el("q").value = b.textContent;
    if (b.textContent === "浮標試營運") el("history").checked = true;
    search().catch(fail);
  });
  await Promise.all([loadOrder(),search(),graph()]);
}
init().catch(fail);
