# Sample media

These files are the public sample shown on the landing page and in the `/demo` walkthrough. They
are NASA interview material, not user recordings. `sample.mp4` is one continuous excerpt and has
the speaker's original audio; the landing reel uses the short clips in [Landing reel](#landing-reel).

## Source

- NASA Scientific Visualization Studio page: <https://svs.gsfc.nasa.gov/14934>
- Original file:
  <https://svs.gsfc.nasa.gov/vis/a010000/a014900/a014934/Kelsey_Young__SOTs_Artemis_II_1.mp4>
- Speaker: Dr. Kelsey Young, Artemis II Lunar Science Lead.
- Window: 00:00:10.000 to 00:01:19.795 of the original, 69.795 s.
- Crop: `1500x844+300+0` from the 1920x1080 original removes the burned-in Artemis logo, then
  scale to 960x540.
- Encode: H.264 (CRF 26, yuv420p), AAC 96k, 48 kHz stereo, MP4 with `+faststart`. Posters are the
  frame at 1.0 s.

`sample.mp4` probes at 69.820 s. The 25 ms difference from the 69.795 s window is AAC priming and
padding at the end.

## Why this window

The window is continuous and in source order. It starts just before the first sentence and ends
when a long pause ends.

- Repeated take: take 1 at 00:11.060-00:14.860, take 2 at 00:49.080-00:52.580. Both takes say the
  first crewed Orion flight. Take 2 leaves out the name Artemis II, so the takes are not
  interchangeable.
- Long pause: 01:12.698-01:19.795, 7.1 s below -40 dBFS. Cutlist's 300 ms handles leave
  01:12.998-01:19.495 as the proposed removal.
- Another pause, 00:40.663-00:48.742, sits between the two takes and is part of the repeated-take
  range. It is not a separate quiet suggestion.

Nothing was spliced, reordered or generated. The window is one cut from the original recording.

## Landing reel

The nine cards use clips from the same Artemis II recording. Clips `01-take-1` and
`06-take-2` form one choice. Clip `10-pause` is the second choice. `05-pause` is left out
because it sits inside the repeated-take range. Clips 02–04 and 07–09 are optional context.
Each video in `clips/` has a matching `.jpg` poster.

The preview uses `sample.mp4` or one of the five files in `cuts/`. Undecided material stays
in the preview. The sample keeps each unanswered choice open for review.

The older `take-1.mp4`, `take-2.mp4` and `reel/` clips below remain on disk for reference.
They use 960x540 H.264 (CRF 27), AAC audio at 96k and `+faststart`. Each poster is a frame
from 1.0 s.

### Kelsey Young studio

`take-1.mp4` and `take-2.mp4` are the two takes of the first-flight line. They and
`03-apollo.mp4`, `06-training.mp4` and `09-orbiter.mp4` come from
[SVS 14934](https://svs.gsfc.nasa.gov/14934), file `Kelsey_Young__SOTs_Artemis_II_1.mp4`
(<https://svs.gsfc.nasa.gov/vis/a010000/a014900/a014934/Kelsey_Young__SOTs_Artemis_II_1.mp4>).
Crop `1500x844+300+0` removes the burned-in Artemis logo, then scale to 960x540.

- `03-apollo.mp4`, from 00:01:20.240 for 5.7 s: "I am too young to remember the Apollo missions, but I am really excited."
- `06-training.mp4`, from 00:03:18.480 for 5.84 s: "Astronauts do a lot of training, both in the classroom and in the field, and in things like mission simulations."
- `09-orbiter.mp4`, from 00:05:53.000 for 7.02 s: "The Lunar Reconnaissance Orbiter has collected such a wonderful and rich scientific data set around the Moon."

### ISS downlink interviews

From the NASA Image and Video Library.

- `04-advice-1.mp4`, from [the Fox13 interview](https://images.nasa.gov/details/iss072m260901634_NASA_Astronaut_Anne_McClain_Talks_with_Fox13_News_Seattle_250331) ([file](https://images-assets.nasa.gov/video/iss072m260901634_NASA_Astronaut_Anne_McClain_Talks_with_Fox13_News_Seattle_250331/iss072m260901634_NASA_Astronaut_Anne_McClain_Talks_with_Fox13_News_Seattle_250331~large.mp4)), cut at 00:01:49.4 for 8.0 s: "It's really one step at a time, intentionally and out to a really far goal in one direction."
- `05-advice-2.mp4`, from [the Army Leadership interview](https://images.nasa.gov/details/iss073m261601400_Space_Station_Astronaut_Discusses_Life_In_Space_With_Army_Leadership_250609) ([file](https://images-assets.nasa.gov/video/iss073m261601400_Space_Station_Astronaut_Discusses_Life_In_Space_With_Army_Leadership_250609/iss073m261601400_Space_Station_Astronaut_Discusses_Life_In_Space_With_Army_Leadership_250609~large.mp4)), cut at 00:06:11.2 for 6.6 s: "And so no matter where you want to get, the most important thing that you're doing is the job that you have right now."
- `07-oregon-1.mp4`, from [the KOIN-TV interview](https://images.nasa.gov/details/iss072m261061434_NASA_Astronaut_Don_Pettit_Talks_with_KOIN-TV_Portland_Oregon_250416) ([file](https://images-assets.nasa.gov/video/iss072m261061434_NASA_Astronaut_Don_Pettit_Talks_with_KOIN-TV_Portland_Oregon_250416/iss072m261061434_NASA_Astronaut_Don_Pettit_Talks_with_KOIN-TV_Portland_Oregon_250416~large.mp4)), cut at 00:06:27.3 for 10.8 s: "Good morning, Emily. Good morning, Travis. How are you folks doing there in good old Oregon?"
- `08-oregon-2.mp4`, from [the KATU-TV interview](https://images.nasa.gov/details/iss072m263031629%20_NASA_Astronaut_Don_Pettit_Talks_with_KATU-TV_Portland_241029) ([file](https://images-assets.nasa.gov/video/iss072m263031629%20_NASA_Astronaut_Don_Pettit_Talks_with_KATU-TV_Portland_241029/iss072m263031629%20_NASA_Astronaut_Don_Pettit_Talks_with_KATU-TV_Portland_241029~large.mp4)), cut at 00:01:24.0 for 12.6 s: "It's a pleasure to be back in Oregon in a special way via radio waves and transmission."

Subtitles are whisper.cpp transcripts, not verified by ear.

## Clips

`clips/` has one clip per transcript segment, in source order. Each clip is cut from the original
with the same crop, scale and encode settings as `sample.mp4`; each poster is the frame at 1.0 s.
Pause clips have empty text and `role: "pause"`.

| Clip | Source range | Role |
| --- | --- | --- |
| `01-take-1` | 00:11.060-00:14.860 | take 1 |
| `02-integrity` | 00:15.180-00:24.320 | single |
| `03-proximity-operations` | 00:24.600-00:33.040 | single |
| `04-flyby` | 00:33.500-00:40.700 | single |
| `05-pause` | 00:40.700-00:48.742 | pause |
| `06-take-2` | 00:49.080-00:52.580 | take 2 |
| `07-checkouts` | 00:52.860-00:59.120 | single |
| `08-lunar-science` | 00:59.840-01:03.740 | single |
| `09-crew-science` | 01:04.200-01:12.720 | single |
| `10-pause` | 01:12.720-01:19.795 | pause |

## Cuts

`cuts/` has one finished video for every decision combination that removes at least one range.
Each cut uses the kept ranges in source order and the same `trim`/`atrim` plus `concat` filter as
`src/RoughCut.Web/Rendering/RenderPlan.cs`. A repeated-take choice removes the take that is not
kept. A quiet removal removes the proposed padded range.

| Cut | Duration | Decisions |
| --- | --- | --- |
| `cut-d1kept-d2removed.mp4` | 63.321 s | keep both takes, remove the pause |
| `cut-d1t1-d2kept.mp4` | 66.316 s | use take 1, keep the pause |
| `cut-d1t1-d2removed.mp4` | 59.818 s | use take 1, remove the pause |
| `cut-d1t2-d2kept.mp4` | 66.024 s | use take 2, keep the pause |
| `cut-d1t2-d2removed.mp4` | 59.526 s | use take 2, remove the pause |

The recommended cut is `cut-d1kept-d2removed.mp4`: 69.820 s before, 63.321 s after. It keeps both
takes because take 2 leaves out the name Artemis II.

## Transcript

faster-whisper small.en with word timestamps, checked against the audio. Corrections are limited
to punctuation, `Artemis 2` to `Artemis II`, and Moon capitalization. Filler words are kept when
they are spoken. Pause segments have empty text.

## Licence

From NASA's Images and Media Usage Guidelines
(<https://www.nasa.gov/nasa-brand-center/images-and-media/>):

> "NASA content – images, audio, video, and media files used in the rendition of 3-dimensional
> models, such as texture maps and polygon data in any format – generally are not subject to
> copyright in the United States. You may use this material for educational or informational
> purposes, including photo collections, textbooks, public exhibits, computer graphical
> simulations and Internet Web pages. This general permission extends to personal Web pages."

> "NASA content used in a factual manner that does not imply endorsement may be used without
> needing explicit permission. NASA should be acknowledged as the source of the material."

The NASA Insignia, logotype, identifiers, and imagery are not in the public domain. This is a
non-commercial thesis artefact that credits NASA and does not imply endorsement.

## Credit

Sample video: NASA Scientific Visualization Studio, SVS 14934 (Dr. Kelsey Young on Artemis II).
The `reel/` ISS downlink interview clips remain on disk for reference only. Used for education;
NASA does not endorse Cutlist.
