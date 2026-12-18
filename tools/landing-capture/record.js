// Records the landing page's screen recordings from the real app (see src/RoughCut.Web/wwwroot/media/landing/README.md).
//
//   node record.js            local take: run Cutlist normally (Network:LoopbackOnly=true)
//   node record.js --hosted   hosted take: run Cutlist with Network__LoopbackOnly=false
//
// Env: BASE (default http://localhost:5120); CAPTURE_USER and CAPTURE_PASSWORD, an owner of a throwaway database, for
// the upload step; CHROME, the Chrome executable. Optional: ONLY=retakes,upload to record some clips.
//
// A scripted cursor drives the page while the Chrome DevTools screencast captures every painted frame with its
// timestamp; ffmpeg rebuilds a constant 30 fps MP4 from those real timings, fades its ends so the loop is soft, and
// takes the poster just after the fade-in.
const { chromium } = require("playwright-core");
const fs = require("fs"), os = require("os"), path = require("path"), { execFileSync } = require("child_process");

const hosted = process.argv.includes("--hosted");
const BASE = process.env.BASE || "http://localhost:5120";
const CHROME = process.env.CHROME || "C:/Program Files/Google/Chrome/Application/chrome.exe";
const ONLY = process.env.ONLY ? process.env.ONLY.split(",") : null;
const W = 1280, H = 800;
const WEB = path.resolve(__dirname, "../../src/RoughCut.Web/wwwroot");
const OUT = path.join(WEB, "media/landing");
const vis = sel => `${sel} >> visible=true`;

const CURSOR = `(() => {
  if (document.getElementById("__cur")) return;
  const c = document.createElement("div"); c.id = "__cur";
  c.innerHTML = '<svg width="22" height="26" viewBox="0 0 22 26"><path d="M2 2v19l5-4.6 3.4 7.4 3.3-1.5-3.3-7.2H17z" fill="#fff" stroke="#111" stroke-width="1.6" stroke-linejoin="round"/></svg><i></i>';
  Object.assign(c.style, { position: "fixed", left: "0", top: "0", zIndex: 2147483647, pointerEvents: "none", transition: "transform 650ms cubic-bezier(.45,0,.2,1)", filter: "drop-shadow(0 2px 3px rgb(0 0 0 / .5))" });
  const s = document.createElement("style");
  s.textContent = "#__cur svg{display:block;transition:scale .12s} #__cur.down svg{scale:.86} #__cur i{position:absolute;left:-14px;top:-14px;width:30px;height:30px;border-radius:50%;border:2px solid #ec6127;opacity:0;scale:.3} #__cur.ring i{animation:__r .5s ease-out} @keyframes __r{0%{opacity:.9;scale:.3}100%{opacity:0;scale:1.3}} *{caret-color:transparent}";
  document.head.append(s); document.body.append(c);
})()`;

async function record(folder, slug, run) {
  if (ONLY && !ONLY.includes(slug)) return;
  const name = slug + (hosted ? "-hosted" : "");
  const browser = await chromium.launch({ executablePath: CHROME, args: ["--autoplay-policy=no-user-gesture-required", "--hide-scrollbars"] });
  const page = await (await browser.newContext({ viewport: { width: W, height: H }, deviceScaleFactor: 1 })).newPage();
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), "cutlist-rec-"));
  const frames = []; let recording = false;
  const cdp = await page.context().newCDPSession(page);
  cdp.on("Page.screencastFrame", async f => {
    if (recording) {
      const file = path.join(dir, `f${String(frames.length).padStart(5, "0")}.jpg`);
      fs.writeFileSync(file, Buffer.from(f.data, "base64"));
      frames.push({ file, t: f.metadata.timestamp });
    }
    await cdp.send("Page.screencastFrameAck", { sessionId: f.sessionId }).catch(() => {});
  });
  let x = W * 0.62, y = H * 0.72;
  const place = () => page.evaluate(([x, y]) => {
    const c = document.getElementById("__cur"); c.style.transition = "none"; c.style.transform = `translate(${x}px,${y}px)`;
    c.offsetWidth; c.style.transition = "transform 650ms cubic-bezier(.45,0,.2,1)";
  }, [x, y]);
  const ui = {
    page,
    wait: ms => page.waitForTimeout(ms),
    async go(url) { await page.goto(BASE + url, { waitUntil: "networkidle" }); await page.evaluate(CURSOR); await place(); },
    async restore() { await page.waitForLoadState("networkidle"); await page.evaluate(CURSOR); await place(); },
    async start() { await cdp.send("Page.startScreencast", { format: "jpeg", quality: 92, maxWidth: W, maxHeight: H, everyNthFrame: 1 }); await page.waitForTimeout(300); recording = true; },
    async move(target, dx = 0.5, dy = 0.5) {
      const el = typeof target === "string" ? page.locator(target).first() : target;
      await el.scrollIntoViewIfNeeded();
      const b = await el.boundingBox(); x = b.x + b.width * dx; y = b.y + b.height * dy;
      await page.evaluate(([x, y]) => document.getElementById("__cur").style.transform = `translate(${x}px,${y}px)`, [x, y]);
      await page.mouse.move(x, y, { steps: 8 }); await page.waitForTimeout(700);
    },
    async click(target, dx, dy) {
      await ui.move(target, dx, dy);
      await page.evaluate(() => { const c = document.getElementById("__cur"); c.classList.remove("ring"); c.offsetWidth; c.classList.add("down", "ring"); });
      await page.mouse.down(); await page.waitForTimeout(110); await page.mouse.up();
      await page.evaluate(() => document.getElementById("__cur")?.classList.remove("down")).catch(() => {});
      await page.waitForTimeout(250); await page.evaluate(CURSOR).catch(() => {});
    },
    // Open a suggestion unless it is already open (choosing a filter can open the first one).
    async open(n) {
      const row = page.locator(vis(`.ed-li[data-n='${n}'] [data-select]`)).first();
      if ((await row.getAttribute("aria-expanded")) === "true") return ui.move(row);
      return ui.click(row);
    },
  };
  await run(ui);
  recording = false; await cdp.send("Page.stopScreencast"); await browser.close();

  const list = ["ffconcat version 1.0"];
  frames.forEach((f, i) => {
    const d = i + 1 < frames.length ? frames[i + 1].t - f.t : 0.6;
    list.push(`file '${f.file.replace(/\\/g, "/")}'`, `duration ${Math.max(d, 0.001).toFixed(4)}`);
  });
  list.push(`file '${frames.at(-1).file.replace(/\\/g, "/")}'`);
  fs.writeFileSync(path.join(dir, "list.txt"), list.join("\n"));
  const total = frames.at(-1).t - frames[0].t + 0.6;
  const mp4 = path.join(OUT, folder, `${name}.mp4`);
  execFileSync("ffmpeg", ["-v", "error", "-y", "-safe", "0", "-f", "concat", "-i", path.join(dir, "list.txt"),
    "-vf", `fps=30,scale=${W}:${H}:flags=lanczos,fade=t=in:st=0:d=0.35,fade=t=out:st=${(total - 0.45).toFixed(2)}:d=0.45,format=yuv420p`,
    "-c:v", "libx264", "-crf", "27", "-preset", "slow", "-tune", "animation", "-movflags", "+faststart", "-an", mp4]);
  execFileSync("ffmpeg", ["-v", "error", "-y", "-ss", "0.6", "-i", mp4, "-frames:v", "1", "-c:v", "libwebp", "-quality", "72",
    path.join(OUT, folder, `${name}.webp`)]);
  fs.rmSync(dir, { recursive: true, force: true });
  console.log(`${folder}/${name}.mp4`, frames.length, "frames", total.toFixed(1) + " s", (fs.statSync(mp4).size / 1024).toFixed(0) + " KB");
}

const DECIDED = "d1=t2&d2=removed&d3=t2&d4=removed&d5=t1&d6=removed&d7=removed&d8=removed";

(async () => {
  // Feature showcase: the podcast demo project.
  await record("features", "retakes", async ui => {
    await ui.go("/demo/podcast"); await ui.wait(2500); await ui.start(); await ui.wait(700);
    await ui.click("article[data-detail='1'] [data-take='1'] .ed-take-play"); await ui.wait(2300);
    await ui.click("article[data-detail='1'] [data-take='2'] .ed-take-play"); await ui.wait(1500);
    await ui.click("article[data-detail='1'] a.ed-choice[data-key='2']"); await ui.wait(2200);
  });
  await record("features", "pauses", async ui => {
    await ui.go("/demo/podcast?d1=t2"); await ui.wait(1500); await ui.start(); await ui.wait(500);
    await ui.click("button[data-filter='pause']"); await ui.wait(400);
    await ui.open(2); await ui.wait(500);
    await ui.click(vis("article[data-detail='2'] [data-preview='after']")); await ui.wait(5200);
    await ui.click(vis("article[data-detail='2'] .ed-choice[data-key='c']")); await ui.wait(1300);
    await ui.open(4); await ui.wait(500);
    await ui.click(vis("article[data-detail='4'] .ed-choice[data-key='c']")); await ui.wait(1800);
  });
  await record("features", "extra", async ui => {
    await ui.go("/demo/podcast?d1=t2&d2=removed&d4=removed"); await ui.wait(1500); await ui.start(); await ui.wait(500);
    await ui.click("button[data-filter='extra']"); await ui.wait(400);
    await ui.open(8); await ui.wait(500);
    await ui.click(vis("article[data-detail='8'] [data-preview='before']")); await ui.wait(4200);
    await ui.click(vis("article[data-detail='8'] .ed-choice[data-key='c']")); await ui.wait(2000);
  });
  await record("features", "finalcut", async ui => {
    await ui.go(`/demo/podcast/export?${DECIDED}`);
    await ui.page.evaluate(async () => {
      const v = document.querySelector("[data-fc-video]"); v.muted = true; v.currentTime = 11.8;
      await new Promise(r => v.readyState >= 3 ? r() : v.addEventListener("canplay", r, { once: true }));
    });
    await ui.wait(800); await ui.start(); await ui.wait(600);
    await ui.move(".fc-side, aside", 0.5, 0.15).catch(() => {}); await ui.wait(900);
    await ui.click("[data-fc-video]", 0.5, 0.45);
    await ui.move("[data-fc-video]", 0.62, 0.62); await ui.wait(6500);
    await ui.click("[data-fc-mode='original']"); await ui.wait(1600);
    await ui.click("[data-fc-mode='cut']"); await ui.wait(1500);
  });

  // How it works.
  await record("steps", "upload", async ui => {
    if (!process.env.CAPTURE_USER || !process.env.CAPTURE_PASSWORD) throw new Error("Set CAPTURE_USER and CAPTURE_PASSWORD for the upload step.");
    await ui.go("/Account/SignIn");
    await ui.page.fill("#UserName", process.env.CAPTURE_USER);
    await ui.page.fill("#Password", process.env.CAPTURE_PASSWORD);
    await Promise.all([ui.page.waitForNavigation(), ui.page.press("#Password", "Enter")]);
    const file = path.join(fs.mkdtempSync(path.join(os.tmpdir(), "cutlist-up-")), "my-intro.mp4");
    fs.copyFileSync(path.join(WEB, "media/sample/sample.mp4"), file);
    await ui.go("/Projects/New"); await ui.wait(800); await ui.start(); await ui.wait(500);
    await ui.click("[data-drop]", 0.5, 0.35);
    await ui.page.setInputFiles("#Recording", file); await ui.wait(900);
    await ui.click("#Title"); await ui.page.fill("#Title", "");
    await ui.page.keyboard.type("My channel intro", { delay: 70 }); await ui.wait(300);
    await ui.click("#Consent"); await ui.wait(400);
    await ui.move("[data-upload-submit]"); await ui.wait(1600);
  });
  await record("steps", "review", async ui => {
    await ui.go("/demo/lesson"); await ui.wait(2500); await ui.start(); await ui.wait(500);
    await ui.click(vis(".ed-li[data-n='3'] [data-select]")); await ui.wait(1200);
    await ui.click(vis("[data-seek]")); await ui.wait(1500);
    await ui.click(vis("button:text-is('Transcript')")); await ui.wait(1800);
    await ui.click(vis("button:text-is('Suggestions')")); await ui.wait(1200);
  });
  await record("steps", "approve", async ui => {
    await ui.go("/demo/product?d1=t2"); await ui.wait(2500); await ui.start(); await ui.wait(500);
    await ui.open(2); await ui.wait(1500);
    await ui.click(vis("article[data-detail='2'] .ed-choice[data-key='2']")); await ui.wait(1400);
    await ui.click("[data-sample-undo]"); await ui.wait(1300);
    await ui.click(vis("article[data-detail='2'] [data-key='l']")); await ui.wait(1600);
  });
  await record("steps", "export", async ui => {
    await ui.go("/demo/export?d1=t2&d2=removed"); await ui.wait(1000); await ui.start(); await ui.wait(500);
    await ui.move(".fc-side, aside", 0.5, 0.12).catch(() => {}); await ui.wait(500);
    await ui.click(vis("a:text-is('Export video')"));
    await ui.restore();
    await ui.page.evaluate(async () => {
      const v = document.querySelector("[data-fc-video]"); v.muted = true;
      await new Promise(r => v.readyState >= 3 ? r() : v.addEventListener("canplay", r, { once: true }));
    });
    await ui.wait(1500);
    await ui.click("[data-fc-video]", 0.5, 0.45); await ui.wait(2500);
    await ui.move("[data-download]"); await ui.wait(1800);
  });
})().catch(e => { console.error(e); process.exit(1); });
