// Jiggicons: animated icons with spatial sound (wwwroot/lib/jiggicons, MIT
// runtime; the icons are licensed, see LICENSE.md there). Only the icons this
// site uses are in lib/jiggicons/icons; add more with
//   JIGGICONS_LICENSE_KEY=... npx jiggicons add <id> --format js --dir src/RoughCut.Web/wwwroot/lib/jiggicons/icons --variants outline
// The key is only for that command. It never goes in this repo.
import { define, register } from "/lib/jiggicons/element.js";
import * as icons from "/lib/jiggicons/icons/index.js";

// Sound is always on: every icon plays its sound with its motion, including
// icons added later. Browsers keep audio silent until the visitor's first
// click or key press, so the first hover before that is quiet.
const withSound = root => {
    for (const el of root.querySelectorAll("jigg-icon:not([sound])")) el.setAttribute("sound", "");
};
withSound(document);
new MutationObserver(() => withSound(document)).observe(document.body, { childList: true, subtree: true });

register(Object.values(icons));
define();
