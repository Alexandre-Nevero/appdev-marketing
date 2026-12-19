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

## Privacy cards ("Your recording stays yours")

`people/` holds the two photos behind the first and third privacy cards. Both are stock photos used under the
[Unsplash License](https://unsplash.com/license) (free for commercial use, no permission or credit required; credited
here anyway). They are not Cutlist users and are not shown using Cutlist.

| File | Photo | Photographer |
| --- | --- | --- |
| `people/on-laptop.webp` | [A woman sitting on a couch using a laptop computer](https://unsplash.com/photos/a-woman-sitting-on-a-couch-using-a-laptop-computer-tq4JDWvUF4w) | Annie Spratt |
| `people/podcaster.webp` | [Man in white crew neck t-shirt wearing black framed eyeglasses](https://unsplash.com/photos/man-in-white-crew-neck-t-shirt-wearing-black-framed-eyeglasses-tkXJoA_sn78) | Kit (formerly ConvertKit) |

Each is an 880x1100 (4:5) crop, WebP quality 70, about 43 KB:

```sh
curl -o laptop.jpg "https://images.unsplash.com/photo-1646323354823-644fd36651bf?w=880&h=1100&fit=crop&q=85&fm=jpg"
ffmpeg -i laptop.jpg -c:v libwebp -quality 70 people/on-laptop.webp
```

The middle card reuses the `reel/6-podcast.webp` still as both the original and the exported file.

## Hero reel

`reel/` holds eight short silent clips (360x576 H.264, 6 s, about 1 MB together) for the cards that slide behind the
phone at the top of the page, each with a WebP still of its first frame as the poster. Each is a centred portrait crop of
one demo recording, from a stretch with no scene cut: `1-sample` (`sample.mp4` from 3 s), `2-podcast` (12 s),
`3-lesson` (22 s), `4-product` (0.2 s, 5.8 s long), `5-sample` (45 s), `6-podcast` (32 s), `7-lesson` (45 s) and
`8-product` (20.2 s). The number in each name sets its place in the reel; the rest says which demo card's findings go
with it. The numbers in the phone and the chips come from those cards (`DemoLibrary.Cards()`), so they change when a
demo is rebuilt. `landing.js` plays only the clips on screen; reduced motion and Save-Data keep the stills.

To replace one, cut the clip and its still from the same time (check the stretch has no cut first, for example with
`ffmpeg -i in.mp4 -vf "select='gt(scene,0.3)',metadata=print" -f null -`):

```sh
ffmpeg -ss 12 -i ../demos/podcast/podcast.mp4 -t 6 -an -vf "crop=ih*0.625:ih,scale=360:576:flags=lanczos,fps=30,format=yuv420p" -c:v libx264 -preset slow -crf 29 -profile:v main -movflags +faststart reel/2-podcast.mp4
ffmpeg -ss 12 -i ../demos/podcast/podcast.mp4 -frames:v 1 -vf "crop=ih*0.625:ih,scale=360:576:flags=lanczos" -c:v libwebp -quality 74 reel/2-podcast.webp
```
