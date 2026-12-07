// Driver for accept_prop_images.py's fresh HTTPS room. This is a browser test, not desktop/device acceptance.
"use strict";
const { chromium } = require("playwright");
const assert = require("node:assert/strict"),
  fs = require("node:fs"),
  path = require("node:path"),
  crypto = require("node:crypto");
const cfg = JSON.parse(fs.readFileSync(0, "utf8")),
  sha = (bytes) => crypto.createHash("sha256").update(bytes).digest("hex");
assert.equal(new URL(cfg.origin).hostname, "127.0.0.1");
const samples = path.resolve(
  __dirname,
  "../PlanningShareFixture/ApprovedSamples",
);
const images = [
  [
    "02_Autumn_fashion.jpg",
    960,
    1440,
    "0884ecc7c547fa1f8c6505fac4dc5ec18ef08e437b224e6937a17d124ebea169",
  ],
  [
    "03_Hair_in_wind.jpg",
    960,
    640,
    "1212a14c1dc4dd873c81fd3fe76b370fac4be95f8a11d84eaec68fc9f5400107",
  ],
];
const files = images.map(([name, , , sum]) => {
  const f = path.join(samples, name);
  assert.equal(sha(fs.readFileSync(f)), sum);
  return f;
});
const report = {
  status: "PARTIAL",
  project: cfg.project,
  mode: "isolated loopback HTTPS; two independent browser identities",
  checks: [],
  images: images.map(([name, w, h, digest]) => ({ name, w, h, digest })),
};
const save = () =>
  fs.writeFileSync(
    path.join(cfg.output, "PROP_IMAGES_BROWSER.json"),
    JSON.stringify(report, null, 2),
  );
let stage = "start",
  clients = [];
const mark = (name, detail = {}) => {
  report.checks.push({ name, ...detail });
  save();
  console.log("PASS", name);
};
const until = async (fn) => {
  let end = Date.now() + 10000;
  while (Date.now() < end) {
    let v = await fn();
    if (v) return v;
    await new Promise((r) => setTimeout(r, 90));
  }
  throw Error("Timed out waiting for " + stage);
};
async function browser(label, width) {
  const context = await chromium.launchPersistentContext(
    path.join(cfg.output, "profile-" + label),
    {
      executablePath: cfg.chrome,
      headless: true,
      viewport: { width, height: width === 1366 ? 768 : 800 },
      serviceWorkers: "block",
      args: [
        "--disable-background-networking",
        "--no-proxy-server",
        "--ignore-certificate-errors-spki-list=" + cfg.spki,
      ],
    },
  );
  clients.push(context);
  context.setDefaultTimeout(5000);
  await context.route("**/*", (r) =>
    new URL(r.request().url()).origin === cfg.origin ? r.continue() : r.abort(),
  );
  return context;
}
const card = (p, id = cfg.prop) =>
  p.locator(`.wb-prop-record[data-record="${id}"]`);
async function props(p) {
  if (await card(p).isVisible()) return;
  const btn = p.locator("#sections button").filter({ hasText: "服化道与道具" });
  if ((await p.locator("#toggleNav").getAttribute("aria-expanded")) === "false")
    await p.locator("#toggleNav").click();
  if (!(await p.locator("#sections").isVisible()))
    await p.locator("#directoryTab").click();
  await btn.click();
  await card(p).waitFor();
}
async function state(p) {
  return p.evaluate(async () => {
    const prefix = /^\/r\/[0-9a-f]{32}\//.exec(location.pathname)[0],
      s = JSON.parse(localStorage.getItem("workbench-session" + prefix));
    const res = await fetch("./api/state", {
      headers: { Authorization: "Bearer " + s.token },
      cache: "no-store",
    });
    if (!res.ok) throw Error("state unavailable");
    const v = await res.json(),
      pg = v.workbench.pages.find((x) => x.section === "props");
    return {
      project: v.project,
      owner: v.me.owner,
      who: v.me.id,
      rev: v.revision,
      rows: pg.data.rows,
      pageVersion: pg.version,
      images: v.blocks
        .filter((b) => b.kind === "image" && !b.removed)
        .map((b) => ({ id: b.id, hash: b.hash })),
      conflicts: v.conflicts.length,
    };
  });
}
const row = (s, id) => s.rows.find((r) => r.id === id);
async function digestImg(img) {
  await until(() =>
    img.evaluate((e) => Boolean(e.currentSrc && e.complete && e.naturalWidth)),
  );
  return img.evaluate(async (e) => {
    await e.decode();
    const btn =
      e.closest("[data-asset]") ||
      document.activeElement?.closest("[data-asset]");
    if (!e.currentSrc.startsWith("blob:")) throw Error("not a project image");
    let id = btn?.dataset.asset;
    if (!id)
      id = [...document.querySelectorAll(".wb-prop-thumb img")].find(
        (t) => t.currentSrc === e.currentSrc,
      )?.parentElement.dataset.asset;
    if (!id) throw Error("displayed image identity unavailable");
    const prefix = /^\/r\/[0-9a-f]{32}\//.exec(location.pathname)[0],
      s = JSON.parse(localStorage.getItem("workbench-session" + prefix)),
      res = await fetch("./api/image/" + id, {
        headers: { Authorization: "Bearer " + s.token },
      });
    if (!res.ok) throw Error("project image not returned");
    const hash = await crypto.subtle.digest("SHA-256", await res.arrayBuffer());
    return [...new Uint8Array(hash)]
      .map((n) => n.toString(16).padStart(2, "0"))
      .join("");
  });
}
async function checkPair(scope, expectedIds) {
  const bs = scope.locator(".wb-prop-thumb");
  assert.equal(await bs.count(), 2);
  for (let i = 0; i < 2; i++) {
    const btn = bs.nth(i),
      im = btn.locator("img");
    assert.equal(await btn.getAttribute("data-asset"), expectedIds[i]);
    assert.equal(await digestImg(im), images[i][3]);
    const d = await im.evaluate((e) => [
      e.naturalWidth,
      e.naturalHeight,
      getComputedStyle(e).objectFit,
      e.clientWidth,
      e.clientHeight,
    ]);
    assert.deepEqual(d.slice(0, 3), [images[i][1], images[i][2], "contain"]);
    assert(d[3] > 0 && d[4] > 0);
  }
}
async function main() {
  let A = await browser("A", 1366),
    B = await browser("B", 900);
  let a = await A.newPage(),
    b = await B.newPage();
  await a.goto(cfg.owner);
  await a.locator("#work").waitFor();
  await props(a);
  const initial = await state(a);
  assert(initial.owner && initial.project === cfg.project);
  assert(!("assetIds" in row(initial, cfg.prop)));
  assert.equal(await card(a).locator(".wb-prop-thumb").count(), 0);
  mark("old rows without assetIds render before any image upload");
  stage = "join distinct synthetic member";
  await a.locator("#people").click();
  const management = a.locator("#panel");
  await management.getByLabel("受邀成员署名").fill("配图验收 B");
  stage = "generate synthetic invite";
  await management
    .getByRole("button", { name: "生成成员邀请", exact: true })
    .click();
  stage = "open synthetic invite";
  await management
    .getByRole("button", { name: "查看邀请码", exact: true })
    .click();
  stage = "read generated synthetic invite";
  const invite = await management.locator("input").inputValue();
  assert(invite.startsWith("invite."));
  stage = "close generated invite panel";
  await management.getByLabel("关闭对话框").click();
  stage = "visit member base";
  await b.goto(cfg.entry + "#props");
  await b.locator("#joinCode").fill(invite);
  stage = "submit member invitation";
  await b.getByRole("button", { name: "进入策划", exact: true }).click();
  await b.locator("#work").waitFor();
  stage = "member navigate props";
  await props(b);
  const sB = await state(b);
  assert(!sB.owner && sB.project === initial.project && sB.who !== initial.who);
  mark("owner and member join by distinct ordinary product routes");
  stage = "all fail without persisting row links";
  let phase = "fail-first",
    ops = [];
  await a.route("**/api/op", async (r) => {
    const data = r.request().postDataJSON();
    if (data?.action !== "image") return r.fallback();
    ops.push([data.text, data.id, phase]);
    if (phase === "fail-first")
      return r.fulfill({
        status: 503,
        contentType: "application/json",
        body: JSON.stringify({ error: "隔离测试：首次发送失败" }),
      });
    if (phase === "partial-ack" && data.text === images[1][0]) {
      let result;
      try {
        result = await r.fetch();
      } catch {
        await r.abort();
        return;
      }
      if (result.status() !== 200) {
        await r.abort();
        return;
      }
      return r.fulfill({
        status: 503,
        contentType: "application/json",
        body: JSON.stringify({ error: "隔离测试：上传已到达但确认丢失" }),
      });
    }
    return r.fallback();
  });
  const first = card(a),
    retry = first.getByRole("button", { name: "重试上传", exact: true });
  const chooser = a.waitForEvent("filechooser");
  await first.getByRole("button", { name: "添加图片", exact: true }).click();
  await (await chooser).setFiles(files);
  await retry.waitFor();
  assert.equal(await first.locator(".wb-prop-thumb").count(), 0);
  let st = await state(b);
  assert.equal(st.images.length, initial.images.length);
  assert.equal(st.pageVersion, initial.pageVersion);
  mark("failed batch: no links, no uploaded assets, retry remains available");
  stage = "partial acknowledgement loss";
  phase = "partial-ack";
  await retry.click();
  await retry.waitFor();
  assert.equal(await first.locator(".wb-prop-thumb").count(), 1);
  st = await state(b);
  assert.equal(st.images.length, initial.images.length + 2);
  assert.equal(st.pageVersion, initial.pageVersion);
  assert.deepEqual(row(st, cfg.prop), row(initial, cfg.prop));
  mark("one success plus lost server acknowledgement: row still private draft");
  stage = "recover failed batch after filtering out and remounting its record";
  const search = a.locator("#canvasHost input[type=search]");
  await search.fill("秋冬全身造型");
  await first.waitFor({ state: "detached" });
  assert(
    !(await card(a, cfg.other)
      .getByRole("button", { name: "重试上传", exact: true })
      .isVisible()),
  );
  await search.fill("");
  await first.waitFor();
  await retry.waitFor();
  assert.equal(await first.locator(".wb-prop-thumb").count(), 1);
  mark(
    "unmount/remount via actual search restores retry on its original record only",
  );
  stage = "idempotent retry";
  phase = "pass";
  await retry.click();
  await until(
    async () => (await first.locator(".wb-prop-thumb").count()) === 2,
  );
  await until(
    async () =>
      !(await first
        .getByRole("button", { name: "添加图片", exact: true })
        .isDisabled()),
  );
  const ids = await first
    .locator(".wb-prop-thumb")
    .evaluateAll((bs) => bs.map((x) => x.dataset.asset));
  assert.equal(new Set(ids).size, 2);
  for (const [i, id] of ids.entries()) {
    const attempts = ops.filter((op) => op[0] === images[i][0]);
    assert(attempts.length >= 1 && attempts.every((op) => op[1] === id));
    assert.equal(
      attempts.filter((x) => x[2] === "pass").length,
      i === 0 ? 0 : 1,
    );
  }
  await checkPair(first, ids);
  assert.equal((await state(a)).images.length, initial.images.length + 2);
  mark(
    "retry preserves per-file IDs and byte-exact portrait and landscape images",
    { ids },
  );
  stage = "save and read from independent member";
  await a.locator("#save").click();
  await until(
    async () =>
      JSON.stringify(row(await state(b), cfg.prop).assetIds) ===
      JSON.stringify(ids),
  );
  await b.reload();
  await props(b);
  await checkPair(card(b), ids);
  st = await state(b);
  assert.deepEqual(row(st, cfg.other), row(initial, cfg.other));
  assert.deepEqual(row(st, cfg.prop).cells, row(initial, cfg.prop).cells);
  assert.equal(st.conflicts, sB.conflicts);
  mark(
    "A saved; B reopened same ordered IDs; all old fields, shot and control row retained",
  );
  stage = "nested lightbox focus, draft and original";
  const bcard = card(b);
  await bcard.getByRole("button", { name: "编辑详情", exact: true }).click();
  const panel = b.locator("#panel"),
    note = panel.getByLabel("备注", { exact: true });
  await note.fill("B 的未保存配饰说明");
  for (const mode of ["blank", "escape"]) {
    const thumb = panel.locator(".wb-prop-thumb").nth(mode === "blank" ? 0 : 1);
    await thumb.scrollIntoViewIfNeeded();
    const before = await panel.evaluate((e) => [window.scrollY, e.scrollTop]);
    await thumb.click();
    const light = b.locator("dialog.wb-prop-lightbox[open]"),
      img = light.locator("img");
    await img.waitFor();
    assert.equal(await digestImg(img), images[mode === "blank" ? 0 : 1][3]);
    await img.click();
    assert(await light.isVisible());
    const box = await img.boundingBox();
    const viewport = b.viewportSize();
    assert(
      box.x >= 0 &&
        box.y >= 0 &&
        box.x + box.width <= viewport.width + 1 &&
        box.y + box.height <= viewport.height + 1,
    );
    if (mode === "blank") await light.click({ position: { x: 4, y: 7 } });
    else await b.keyboard.press("Escape");
    await light.waitFor({ state: "detached" });
    assert(await panel.isVisible());
    assert.equal(await note.inputValue(), "B 的未保存配饰说明");
    assert(await thumb.evaluate((e) => document.activeElement === e));
    assert.deepEqual(
      await panel.evaluate((e) => [window.scrollY, e.scrollTop]),
      before,
    );
  }
  await panel.getByRole("button", { name: "应用到表格", exact: true }).click();
  await b.locator("#save").click();
  await until(
    async () =>
      row(await state(a), cfg.prop).cells.notes === "B 的未保存配饰说明",
  );
  mark(
    "nested preview closes by backdrop / Esc only; focus, scroll and pending member text retained",
  );
  stage = "full browser restart";
  await A.close();
  await B.close();
  clients = [];
  A = await browser("A", 1366);
  B = await browser("B", 390);
  a = await A.newPage();
  b = await B.newPage();
  for (const p of [a, b]) {
    await p.goto(cfg.entry + "#props");
    await p.locator("#work").waitFor();
    await props(p);
    await checkPair(card(p), ids);
    const view = await state(p);
    assert.equal(view.who, p === a ? initial.who : sB.who);
    assert.equal(row(view, cfg.prop).cells.notes, "B 的未保存配饰说明");
    assert.deepEqual(row(view, cfg.other), row(initial, cfg.other));
    assert.equal(view.images.length, initial.images.length + 2);
  }
  assert(
    await b.evaluate(
      () => document.documentElement.scrollWidth <= innerWidth + 1,
    ),
  );
  stage = "narrow visible thumbnail opens after restart";
  await card(b).locator(".wb-prop-thumb").first().click();
  await b.locator(".wb-prop-lightbox img").evaluate((e) => e.decode());
  await b.screenshot({ path: path.join(cfg.output, "narrow-lightbox.png") });
  await b.keyboard.press("Escape");
  await a.screenshot({
    path: path.join(cfg.output, "owner-reopened-props.png"),
  });
  mark(
    "independent profile restarts and 390px member original view; B note and A images persisted",
  );
  stage = "member uploads landscape collar pin on the second row";
  // Original synthetic QA diagram, not a photograph or a client asset.
  const png = Buffer.from(
    await b.evaluate(() => {
      const c = document.createElement("canvas");
      c.width = 864;
      c.height = 288;
      const g = c.getContext("2d");
      g.fillStyle = "#283638";
      g.fillRect(0, 0, c.width, c.height);
      g.strokeStyle = "#e2e7e3";
      g.lineWidth = 7;
      g.beginPath();
      g.moveTo(175, 175);
      g.lineTo(667, 98);
      g.stroke();
      g.beginPath();
      g.ellipse(174, 176, 35, 17, -0.2, 0, Math.PI * 2);
      g.stroke();
      g.fillStyle = "#e2e7e3";
      g.font = "20px sans-serif";
      g.fillText("SYNTHETIC QA / COLLAR PIN DETAIL", 28, 40);
      return c.toDataURL("image/png").split(",")[1];
    }),
    "base64",
  );
  const second = card(b, cfg.other),
    payload = {
      name: "合成道具-领针细节.png",
      mimeType: "image/png",
      buffer: png,
    };
  // Original full-length outfit card. A clear margin above the hat and below both boot soles
  // makes clipping visible without relying on an actual model's photograph.
  const portrait = Buffer.from(
    await b.evaluate(() => {
      const c = document.createElement("canvas");
      c.width = 960;
      c.height = 1440;
      const g = c.getContext("2d");
      g.fillStyle = "#efe5d8";
      g.fillRect(0, 0, 960, 1440);
      const poly = (fill, points) => {
        g.beginPath();
        points.forEach(([x, y], i) => (i ? g.lineTo(x, y) : g.moveTo(x, y)));
        g.closePath();
        g.fillStyle = fill;
        g.fill();
      };
      const ellipse = (fill, x, y, rx, ry) => {
        g.fillStyle = fill;
        g.beginPath();
        g.ellipse(x, y, rx, ry, 0, 0, 2 * Math.PI);
        g.fill();
      };
      g.fillStyle = "#812f31";
      g.fillRect(0, 0, 960, 110);
      g.fillStyle = "white";
      g.font = "bold 54px sans-serif";
      g.textAlign = "center";
      g.fillText("合成样图 · 全身造型", 480, 76);
      ellipse("#ccbfaf", 494, 1320, 209, 18);
      poly("#423d3b", [
        [383, 877],
        [474, 872],
        [459, 1158],
        [391, 1165],
      ]);
      poly("#504944", [
        [479, 875],
        [575, 872],
        [608, 1162],
        [527, 1164],
      ]);
      poly("#372c29", [
        [379, 1043],
        [467, 1043],
        [451, 1241],
        [457, 1299],
        [302, 1299],
        [300, 1280],
        [377, 1246],
      ]);
      poly("#44332b", [
        [511, 1043],
        [592, 1031],
        [614, 1242],
        [676, 1279],
        [685, 1300],
        [532, 1300],
        [532, 1251],
      ]);
      g.fillStyle = "#201f1e";
      g.fillRect(301, 1296, 157, 12);
      g.fillRect(531, 1297, 155, 12);
      ellipse("#382e29", 478, 319, 76, 88);
      ellipse("#c29478", 485, 326, 52, 68);
      g.fillStyle = "#ac8064";
      g.fillRect(458, 368, 47, 63);
      poly("#544032", [
        [400, 270],
        [420, 202],
        [492, 177],
        [544, 209],
        [565, 269],
      ]);
      ellipse("#513b30", 482, 271, 113, 18);
      poly("#955237", [
        [453, 394],
        [384, 407],
        [345, 432],
        [316, 575],
        [288, 702],
        [332, 726],
        [386, 590],
        [346, 997],
        [589, 1012],
        [633, 988],
        [569, 602],
        [633, 718],
        [668, 688],
        [605, 480],
        [562, 418],
        [507, 394],
      ]);
      ellipse("#bd927b", 306, 717, 19, 27);
      ellipse("#bd927b", 654, 705, 17, 26);
      poly("#6f3a30", [
        [442, 398],
        [402, 447],
        [434, 465],
        [416, 486],
        [487, 579],
        [468, 433],
      ]);
      poly("#c08253", [
        [512, 397],
        [552, 429],
        [520, 461],
        [540, 481],
        [477, 556],
      ]);
      poly("#79432f", [
        [385, 626],
        [568, 621],
        [574, 644],
        [383, 650],
      ]);
      for (const y of [548, 597, 681, 760, 841, 923])
        ellipse("#372b27", 480, y, 7, 7);
      g.strokeStyle = "#e7e4df";
      g.lineWidth = 7;
      g.beginPath();
      g.moveTo(506, 457);
      g.lineTo(539, 446);
      g.stroke();
      g.fillStyle = "#563d32";
      g.font = "30px sans-serif";
      g.fillText("长外套 / 长靴 / 左翻领领针", 480, 1390);
      return c.toDataURL("image/png").split(",")[1];
    }),
    "base64",
  );
  const thirdFiles = [
    {
      name: "合成全身造型-长外套与长靴.png",
      mimeType: "image/png",
      buffer: portrait,
    },
    payload,
  ];
  const sums = [sha(portrait), sha(png)];
  assert.equal(
    row(initial, cfg.other).cells.notes,
    "试装时保留长靴，银色领针别在左翻领。",
  );
  await second.getByRole("button", { name: "编辑详情", exact: true }).click();
  const details = b.locator("#panel"),
    thirdChooser = b.waitForEvent("filechooser");
  await details.getByRole("button", { name: "添加图片", exact: true }).click();
  await (await thirdChooser).setFiles(thirdFiles);
  await until(
    async () => (await details.locator(".wb-prop-thumb").count()) === 2,
  );
  await details
    .getByRole("button", { name: "应用到表格", exact: true })
    .click();
  await b.locator("#save").click();
  await until(
    async () => row(await state(a), cfg.other).assetIds?.length === 2,
  );
  await a.reload();
  await props(a);
  const ownerRow = card(a, cfg.other),
    afterMember = await state(a),
    memberIds = row(afterMember, cfg.other).assetIds;
  assert.deepEqual(row(afterMember, cfg.prop).assetIds, ids);
  assert.deepEqual(
    row(afterMember, cfg.other).cells,
    row(initial, cfg.other).cells,
  );
  assert.equal(afterMember.images.length, initial.images.length + 4);
  await ownerRow.locator(".wb-prop-thumb").first().scrollIntoViewIfNeeded();
  await a.screenshot({
    path: path.join(cfg.output, "owner-member-upload-props.png"),
    animations: "disabled",
  });
  const hashPair = async (scope) => {
    for (let i = 0; i < 2; i++) {
      const thumb = scope.locator(".wb-prop-thumb").nth(i);
      assert.equal(await thumb.getAttribute("data-asset"), memberIds[i]);
      assert.equal(await digestImg(thumb.locator("img")), sums[i]);
    }
  };
  await hashPair(ownerRow);
  for (let i = 0; i < 2; i++) {
    const thumb = ownerRow.locator(".wb-prop-thumb").nth(i);
    await thumb.scrollIntoViewIfNeeded();
    const offset = () =>
      thumb.evaluate((e) => [
        scrollY,
        document.querySelector(".wb-main").scrollTop,
        e.closest("[data-record]").dataset.record,
      ]);
    const before = await offset();
    await thumb.click();
    const light = a.locator("dialog.wb-prop-lightbox[open]");
    const img = light.locator("img");
    assert.equal(await digestImg(img), sums[i]);
    if (i === 1)
      await a.screenshot({
        path: path.join(cfg.output, "owner-member-pin-original.png"),
        animations: "disabled",
      });
    await light.click({ position: { x: 4, y: 7 } });
    await light.waitFor({ state: "detached" });
    assert(await thumb.evaluate((e) => document.activeElement === e));
    assert.deepEqual(await offset(), before);
  }
  mark(
    "B uploads two new assets; A opens both originals, clicks actual outside area and returns to same record, focus and scroll",
    {
      memberIds,
      dimensions: [
        [960, 1440],
        [864, 288],
      ],
      digests: sums,
    },
  );
  await A.close();
  await B.close();
  clients = [];
  for (const [role, id] of [
    ["A", initial.who],
    ["B", sB.who],
  ]) {
    const c = await browser(role, role === "A" ? 1366 : 390);
    const p = await c.newPage();
    await p.goto(cfg.entry + "#props");
    await card(p).waitFor();
    await hashPair(card(p, cfg.other));
    await checkPair(card(p), ids);
    const s = await state(p);
    assert.equal(s.who, id);
    assert.deepEqual(row(s, cfg.other).assetIds, memberIds);
    assert.equal(s.images.length, initial.images.length + 4);
    if (role === "A") a = p;
    else b = p;
  }
  mark(
    "both browser processes fully reopened after B upload; both records, roles, paired IDs and original bytes retained",
  );
  stage = "prepare 31 saved links using real input";
  const edgeCard = card(a),
    edgeFiles = [];
  for (let i = 0; i < 31; i++) {
    const data = await a.evaluate((index) => {
      const c = document.createElement("canvas");
      c.width = index === 29 ? 1600 : 40;
      c.height = index === 29 ? 80 : 30;
      const g = c.getContext("2d");
      g.fillStyle = `rgb(${40 + index * 4},55,70)`;
      g.fillRect(0, 0, c.width, c.height);
      g.fillStyle = "white";
      g.fillRect(0, 0, 2, c.height);
      g.fillStyle = "red";
      g.fillRect(c.width - 2, 0, 2, c.height);
      return c.toDataURL("image/png").split(",")[1];
    }, i);
    edgeFiles.push({
      name: `合成容量样片-${i + 1}.png`,
      mimeType: "image/png",
      buffer: Buffer.from(data, "base64"),
    });
  }
  const add = async (scope, selected) => {
    const choose = a.waitForEvent("filechooser");
    await scope.getByRole("button", { name: "添加图片", exact: true }).click();
    await (await choose).setFiles(selected);
  };
  await add(edgeCard, edgeFiles.slice(0, 29));
  await until(
    async () => (await edgeCard.locator(".wb-prop-thumb").count()) === 31,
  );
  await a.locator("#save").click();
  await until(async () => row(await state(b), cfg.prop).assetIds.length === 31);
  const at31 = await state(a);
  stage = "reject excess batch without orphan uploads";
  await add(edgeCard, edgeFiles.slice(29));
  const limitMessage = edgeCard.getByRole("status");
  await until(async () => /32/.test(await limitMessage.innerText()));
  assert.equal(await edgeCard.locator(".wb-prop-thumb").count(), 31);
  assert.equal((await state(a)).images.length, at31.images.length);
  await add(edgeCard, [edgeFiles[29]]);
  await until(
    async () => (await edgeCard.locator(".wb-prop-thumb").count()) === 32,
  );
  await a.locator("#save").click();
  await until(async () => row(await state(b), cfg.prop).assetIds.length === 32);
  assert.equal((await state(a)).images.length, at31.images.length + 1);
  const limitButton = edgeCard.getByRole("button", {
    name: "添加图片",
    exact: true,
  });
  if (await limitButton.isEnabled()) {
    await add(edgeCard, [edgeFiles[30]]);
    await until(async () => /32/.test(await limitMessage.innerText()));
  }
  assert.equal((await state(a)).images.length, at31.images.length + 1);
  assert.equal(await edgeCard.locator(".wb-prop-thumb").count(), 32);
  await b.reload();
  await card(b).waitFor();
  const extreme = card(b).locator(".wb-prop-thumb").nth(31);
  await extreme.click();
  const panorama = b.locator("dialog.wb-prop-lightbox[open] img");
  assert.equal(await digestImg(panorama), sha(edgeFiles[29].buffer));
  const shape = await panorama.evaluate((e) => {
    const r = e.getBoundingClientRect();
    return {
      width: r.width,
      height: r.height,
      nw: e.naturalWidth,
      nh: e.naturalHeight,
      fit: getComputedStyle(e).objectFit,
      left: r.left,
      right: r.right,
      top: r.top,
      bottom: r.bottom,
    };
  });
  assert.equal(shape.nw, 1600);
  assert.equal(shape.nh, 80);
  assert.equal(shape.fit, "contain");
  assert(Math.abs(shape.width / shape.height - 20) < 0.1);
  assert(
    shape.left >= 0 &&
      shape.right <= 390.1 &&
      shape.top >= 0 &&
      shape.bottom <= 800.1,
  );
  await b.keyboard.press("Escape");
  assert(await extreme.evaluate((e) => document.activeElement === e));
  mark(
    "31+2 rejects before upload; 31+1 reaches 32; 33rd creates no orphan; 20:1 original fully fits narrow member viewport",
    { source: [1600, 80], rendered: [shape.width, shape.height] },
  );
  report.status = "PASS";
  save();
}
main()
  .catch((e) => {
    report.failedStage = stage;
    report.error = String(e.message)
      .split("\n")[0]
      .replace(
        /https?:\/\/\S+|(?:owner-once|member|invite)\.[\w.]+/g,
        "[omitted]",
      );
    save();
    console.error(stage, report.error);
    process.exitCode = 1;
  })
  .finally(async () => {
    for (const c of clients) await c.close().catch(() => {});
  });
