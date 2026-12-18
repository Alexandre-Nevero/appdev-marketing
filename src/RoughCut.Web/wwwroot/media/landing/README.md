# Landing screen recordings

The landing page's feature showcase ("An editor built around your decisions") and "How it works" play these clips.
Each one is a screen recording of the real Cutlist app, made by a script. None of them is a mock-up or an edited
animation.

| Folder | Clip | What happens | Page recorded |
| --- | --- | --- | --- |
| `features` | `retakes` | Both takes of a repeated line play. Take 2 is chosen, and take 1 turns into a cut on the timeline. | `/demo/podcast` |
| `features` | `pauses` | A long pause is previewed with the cut applied, then trimmed. A second pause is trimmed. | `/demo/podcast` |
| `features` | `extra` | The silent end of the recording plays, then is trimmed. | `/demo/podcast` |
| `features` | `finalcut` | The final-cut preview plays the original and skips the removed pause. Original and Your cut are compared. | `/demo/podcast/export` |
| `steps` | `upload` | A video is chosen, the project is named and permission is confirmed. Nothing is submitted. | `/Projects/New` (signed in) |
| `steps` | `review` | A suggestion is opened, its place is played and the transcript is shown. | `/demo/lesson` |
| `steps` | `approve` | A take is chosen, undone, then kept for later. | `/demo/product` |
| `steps` | `export` | The sample is exported and its ready file plays. | `/demo/export` (the sample's pre-rendered cut) |

Every clip comes in two takes. `{name}.mp4` is recorded with Cutlist in local mode, where the editor and upload page
say the video stays on this computer. `{name}-hosted.mp4` is recorded in hosted mode (`Network__LoopbackOnly=false`),
where they say it is uploaded to the server. The landing page picks the take that matches how it is running. Posters
are `{name}.webp` and `{name}-hosted.webp`, taken 0.6 s in, just after the fade-in.

Each clip is 1280x800, 30 fps H.264 (CRF 27, `-tune animation`), silent and `+faststart`. Most are 0.3–0.7 MB.

## How the landing page uses them

This follows the CapCut desktop editor page's pattern, with Cutlist's own content and colours:

- The clips in a section sit stacked in one grid cell. Only the chosen one is visible, and switching cross-fades over
  250 ms (`opacity .25s ease-in-out`).
- Hover (with a 70 ms intent delay), click or arrow keys choose a clip. A clip loads only when it is first chosen
  (`preload="none"` until then). It plays muted and looped only while its section is on screen.
- With reduced motion or Save-Data on, nothing plays by itself. The chosen clip shows its poster and controls.

## Re-recording

Re-record after any visible change to the editor, the final-cut page or the upload page.

1. Build Cutlist and run it in Development with jobs off. Use a throwaway database: the upload step needs a signed-in
   owner, and nothing should touch real projects.

   ```
   ConnectionStrings__RoughCut="Server=(localdb)\MSSQLLocalDB;Database=roughcut_capture;Integrated Security=true;TrustServerCertificate=true"
   dotnet run --project src/RoughCut.Web -- create-owner capture     # type a password
   Jobs__Enabled=false ASPNETCORE_URLS=http://localhost:5120 dotnet run --project src/RoughCut.Web --no-launch-profile
   ```

2. Record the local take:

   ```
   cd tools/landing-capture && npm install
   CAPTURE_USER=capture CAPTURE_PASSWORD=... node record.js
   ```

3. Restart the app with `Network__LoopbackOnly=false` (still on localhost) and record the hosted take with
   `node record.js --hosted`.
4. Drop the `roughcut_capture` database.

`ONLY=retakes,upload node record.js` records only some clips. The tool needs FFmpeg on PATH and Chrome. Set `CHROME`
if Chrome is not in the default Windows location.

The NASA footage inside the editor is the demo-project media. Its sources and licence are in `../demos/README.md` and
`../sample/README.md`.

## Hero reel

`reel/` holds eight portrait stills (360x576 WebP, about 16 KB each) for the cards that slide behind the phone at the
top of the page. Each is one frame of a demo recording, cropped around the speaker: `1-sample` (`sample.mp4` at 3 s),
`2-podcast` (12 s), `3-lesson` (22 s), `4-product` (3 s), `5-sample` (32 s), `6-podcast` (32 s), `7-lesson` (45 s) and
`8-product` (22 s). The number in each name sets its place in the reel; the rest of the name says which demo card's
findings go with it. The numbers in the phone and the chips come from those cards (`DemoLibrary.Cards()`), so they
change when a demo is rebuilt. To replace a frame:

```sh
ffmpeg -ss 12 -i ../demos/podcast/podcast.mp4 -frames:v 1 -vf "crop=ih*5/8:ih,scale=360:576" -c:v libwebp -quality 78 reel/2-podcast.webp
```
