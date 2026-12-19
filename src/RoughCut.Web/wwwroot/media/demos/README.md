# Demo projects

The landing page's "See what Cutlist can do." section opens these recordings in the real editor
(`/demo/{slug}`). Each folder holds:

- `{slug}.mp4`: the clip.
- `poster.jpg`: its card and player poster.
- `demo.json`: the transcript, sections and suggestions Cutlist found in that clip.
- `peaks.json`: the clip's waveform.

The first card, "Creator introduction", is the existing sample in `../sample` (see its README).

## Where the suggestions come from

Nothing in `demo.json` is written by hand. The Cutlist pipeline produced it from the clip in the
same folder, run by
[`DemoLibraryBuild`](../../../../../tests/RoughCut.Web.Tests/DemoLibraryBuild.cs):

1. Import with a signed-in owner (`/Projects/Import`).
2. Normalize and transcribe locally with whisper.cpp 1.9.5 and `ggml-base.bin`
   (SHA-256 `60ed5bc3…2efe`).
3. Run `AutoPipeline` until an analysis run exists. That covers the repeated-take proposals, the
   quiet detector at -40 dBFS / 1500 ms minimum / 300 ms handles, and extra footage.
4. Save the review screen the editor would show, plus `/Projects/{id}/peaks`.

To rebuild after changing a clip or the detectors, run this from the repo root. It needs ffmpeg,
whisper and the model, configured as in the other real-media tests.

```
dotnet test tests/RoughCut.Web.Tests --filter "FullyQualifiedName~DemoLibraryBuild"
```

Each suggestion starts undecided. The visitor's choices live only in the address (`?d1=t2&d2=removed`),
and nothing is stored. The final-cut page plays the original and skips the removed ranges. It is
labelled "Preview" and does not render an MP4.

Transcripts are shown exactly as Whisper (base model) wrote them, mistakes included. Examples:
"Laurel" for Loral, "by canore" in the lesson. In the podcast, the host says "off the hook" twice
near the start. The `small.en` model hears this, but the base model transcribes it differently,
so Cutlist does not flag it. That is real engine behaviour and was left as it is.

## Sources

All three are NASA recordings from the NASA Image and Video Library. Each is one continuous window
of the `~medium` (1280x720) file. Nothing was spliced, reordered or generated.

| Slug | Source | Window in source | Clip length |
| --- | --- | --- | --- |
| `podcast` | [NASA Astronaut Discusses Life In Space With Simon Sinek Podcast](https://images.nasa.gov/details/iss073m261981303_NASA_Astronaut_Discusses_Life_In_Space_With_Simon_Sinek_Podcast__250717) (17 July 2025, Jonny Kim) | 721.75 s + 94.55 s | 94.55 s |
| `lesson` | [Expedition 70 Astronaut Loral O’Hara Talks with Purdue University Students](https://images.nasa.gov/details/iss070m260031613_Expedition_70_Astronaut_Loral_O%E2%80%99Hara_Talks_with_Purdue_University_Students_240103) (3 January 2024) | 680.5 s + 77.75 s | 77.77 s |
| `product` | [Introducing Artemis Generation Spacesuits](https://images.nasa.gov/details/NHQ_2019_1015_Introducing%20Artemis%20Generation%20Spacesuits) (15 October 2019, Amy Ross and Jim Bridenstine) | 240.0 s + 77.1 s | 77.10 s |

Windows start and end on sentence boundaries. They were chosen because the speakers really do
repeat phrases or leave long gaps there. We checked this against NASA's human captions for the
Purdue downlink and against a `small.en` transcript for all three.

What each clip contains, as Cutlist found it:

- `podcast`: three repeated phrases ("The privilege of bad experience", "can come out of a bad
  experience", "What was the specific story"), four long pauses over the space-to-ground delay,
  and extra footage at the end.
- `lesson`: the silence before the answer starts, a 5 s gap mid-answer, and "it for other crews
  and" said twice.
- `product`: two lines said twice ("on the surface of the moon", and the temperature line). The
  second pair is flagged because its numbers differ ("250" vs "minus 250"). This is a presenter
  repeating a point rather than a botched retake, and the card describes it that way.

## Encode

```
ffmpeg -ss <start> -i <source~medium.mp4> -t <length> -vf "scale=960:540:flags=lanczos,fps=30" \
  -c:v libx264 -crf 26 -preset slow -pix_fmt yuv420p \
  -c:a aac -b:a 96k -ar 48000 -ac 2 -movflags +faststart {slug}.mp4
```

`product` uses CRF 27. Posters are single frames, at 20 s (podcast), 30 s (lesson) and 1 s
(product), scaled to 960x540 JPEG.

## Licence and credit

NASA material is generally not subject to copyright in the United States. It is used here for
education and is credited on the landing page and in the footer. NASA does not endorse Cutlist,
and the landing page says so.

We did not use the stock libraries the brief suggested (Pexels, Pixabay, Mixkit, Coverr). Their
talking-head clips are silent or have music beds, so no transcript or retake detection would be
real. They also refuse automated downloads, which rules out a checked, reproducible copy. We could
not make a purpose-made recording either. These public recordings, with speech Cutlist really
analysed, are the honest alternative. To replace one with a controlled recording, drop the clip
here and rerun the build.
