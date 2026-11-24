#!/usr/bin/env sh
# Regenerates the synthetic media fixtures in this folder (FRD §5.2 Q:input, §7 TC-001/TC-006).
# Usage (Git Bash on Windows works):  sh make-fixtures.sh
# Uses $FFMPEG if set, otherwise ffmpeg on PATH. Synthetic test patterns only: no real people or speech.
set -eu

FFMPEG="${FFMPEG:-ffmpeg}"
cd "$(dirname "$0")"
TMP="$(mktemp -d)"
trap 'rm -rf "$TMP"' EXIT

ff() { "$FFMPEG" -hide_banner -loglevel error -y "$@"; }

# Same deterministic encoding for every fixture.
BITEXACT="-map_metadata -1 -fflags +bitexact -flags:v +bitexact -flags:a +bitexact"
H264="-c:v libx264 -preset veryfast -pix_fmt yuv420p"
AAC="-c:a aac -b:a 64k"
video() { echo "testsrc2=size=${1:-320x180}:rate=${2:-30}"; }
tone="sine=frequency=440:sample_rate=48000"

# --- Supported: one H.264 + one AAC, constant 30 fps, <= 1920x1080, no rotation, zero start ---
ff -f lavfi -i "$(video)" -f lavfi -i "$tone" -t 2 $H264 $AAC $BITEXACT -movflags +faststart valid.mp4

# 6 s render fixture: a white frame and a 1 kHz beep start together at 0,1,2,3,4,5 s (A/V sync markers).
ff -f lavfi -i "$(video),drawbox=x=0:y=0:w=iw:h=ih:color=white:t=fill:enable='eq(mod(n\,30)\,0)'" \
   -f lavfi -i "aevalsrc='if(lt(mod(t\,1)\,1/30)\,sin(2*PI*1000*t)\,0)':s=48000" \
   -t 6 $H264 $AAC $BITEXACT -movflags +faststart render-6s.mp4

# Subtitle stream present: allowed, but disclosed and not preserved.
printf '1\n00:00:00,000 --> 00:00:01,500\nSample caption\n' > "$TMP/cap.srt"
ff -f lavfi -i "$(video)" -f lavfi -i "$tone" -i "$TMP/cap.srt" -map 0:v -map 1:a -map 2:s -t 2 \
   $H264 $AAC -c:s mov_text $BITEXACT with-subtitles.mp4

# --- Unsupported: each file breaks exactly one rule ---
ff -f lavfi -i "$(video)" -f lavfi -i "$tone" -t 2 -c:v mpeg4 $AAC $BITEXACT video-mpeg4.mp4
ff -f lavfi -i "$(video)" -f lavfi -i "$tone" -t 2 $H264 -c:a libmp3lame $BITEXACT audio-mp3.mp4
ff -f lavfi -i "$(video)" -t 2 $H264 $BITEXACT no-audio.mp4
ff -f lavfi -i "$(video)" -f lavfi -i "$tone" -f lavfi -i "sine=frequency=880:sample_rate=48000" \
   -map 0 -map 1 -map 2 -t 2 $H264 $AAC $BITEXACT two-audio-tracks.mp4
ff -f lavfi -i "$(video 320x180 25)" -f lavfi -i "$tone" -t 2 $H264 $AAC $BITEXACT fps-25.mp4
# Variable frame rate: keep every frame in the first second, then only every third frame.
ff -f lavfi -i "$(video),select='lt(n\,30)+not(mod(n\,3))'" -f lavfi -i "$tone" -t 2 -fps_mode passthrough \
   $H264 $AAC $BITEXACT vfr.mp4
ff -f lavfi -i "$(video 2560x1440)" -f lavfi -i "$tone" -t 1 $H264 $AAC $BITEXACT res-1440p.mp4
ff -display_rotation 90 -i valid.mp4 -c copy $BITEXACT rotated-90.mp4
ff -i valid.mp4 -c copy -output_ts_offset 1 $BITEXACT start-offset.mp4
# 601 s: just over the 600000 ms cap. Tiny picture and low bitrate keep the file small.
ff -f lavfi -i "color=c=gray:size=64x36:rate=30" -f lavfi -i "anullsrc=r=48000:cl=mono" -t 601 \
   $H264 -c:a aac -b:a 16k $BITEXACT over-10-minutes.mp4

# --- Not usable media ---
printf 'This is a text file with an .mp4 name.\n' > not-media.mp4
# No faststart, so the index sits at the end; keeping only the first 4 KiB leaves no usable index.
ff -i valid.mp4 -c copy $BITEXACT "$TMP/end-index.mp4"
head -c 4096 "$TMP/end-index.mp4" > truncated.mp4

echo "Fixtures written to $(pwd)"
