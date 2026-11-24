# Media fixtures

Synthetic test patterns for import validation (FRD §5.2 Q:input, TC-001) and render checks (TC-006). No real people or speech. Regenerate with `sh make-fixtures.sh` (uses `$FFMPEG` or `ffmpeg` on PATH).

Generated and probed with FFmpeg 9.1 (gyan.dev full build). A different FFmpeg build may produce different bytes; the properties below are what matter.

| File | Expected outcome | Observed property (ffprobe) |
|---|---|---|
| `valid.mp4` | Accept | H.264 320×180 30/1 + AAC, 2.000 s, start 0 |
| `render-6s.mp4` | Accept; TC-006 render source | 6.000 s, 180 frames; one white frame at frames 0, 30, 60, 90, 120, 150 and a 1 kHz beep starting at 0–5 s (A/V sync markers) |
| `with-subtitles.mp4` | Accept; disclose subtitle, do not preserve it | Valid streams plus one `mov_text` stream |
| `video-mpeg4.mp4` | Reject: video codec | MPEG-4 Part 2 video |
| `audio-mp3.mp4` | Reject: audio codec | MP3 audio |
| `no-audio.mp4` | Reject: missing audio | Video stream only |
| `two-audio-tracks.mp4` | Reject: extra audio track | Two AAC streams |
| `fps-25.mp4` | Reject: frame rate | Constant 25 fps |
| `vfr.mp4` | Reject: variable frame rate | `r_frame_rate` still says 30/1; `avg_frame_rate` 200/9 and frame timestamps reveal it |
| `res-1440p.mp4` | Reject: resolution | 2560×1440 |
| `rotated-90.mp4` | Reject: rotation | Display matrix rotation 90 |
| `start-offset.mp4` | Reject: non-zero start | Video starts at 1.000 s, audio at 0.979 s |
| `over-10-minutes.mp4` | Reject: duration | 601.000 s (cap is 600 000 ms) |
| `not-media.mp4` | Reject: not media | Text file; ffprobe: "moov atom not found" |
| `truncated.mp4` | Reject: corrupt | First 4 KiB of a file whose index is at the end; ffprobe: "moov atom not found" |

Byte limit (1 GiB) and exact-boundary values are covered by unit tests, not by fixture files.
