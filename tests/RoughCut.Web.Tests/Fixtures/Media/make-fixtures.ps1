# Regenerates the synthetic media fixtures in this folder (FRD §5.2 Q:input, §7 TC-001 and TC-006).
# Run from Developer PowerShell:  .\make-fixtures.ps1
# Uses $env:FFMPEG if set, otherwise ffmpeg on PATH. Test patterns only: no real people or speech.
$ErrorActionPreference = 'Stop'
$ffmpeg = if ($env:FFMPEG) { $env:FFMPEG } else { 'ffmpeg' }
Set-Location $PSScriptRoot
$tmp = New-Item -ItemType Directory -Path (Join-Path ([IO.Path]::GetTempPath()) ([Guid]::NewGuid()))

function Invoke-Ffmpeg {
    & $ffmpeg -hide_banner -loglevel error -y @args
    if ($LASTEXITCODE -ne 0) { throw "ffmpeg failed: $args" }
}

$exact = '-map_metadata', '-1', '-fflags', '+bitexact', '-flags:v', '+bitexact', '-flags:a', '+bitexact'
$h264  = '-c:v', 'libx264', '-preset', 'veryfast', '-pix_fmt', 'yuv420p'
$aac   = '-c:a', 'aac', '-b:a', '64k'
$video = 'testsrc2=size=320x180:rate=30'
$tone  = 'sine=frequency=440:sample_rate=48000'

try {
    # Supported: one H.264 + one AAC, constant 30 fps, at most 1920x1080, no rotation, starts at 0
    Invoke-Ffmpeg -f lavfi -i $video -f lavfi -i $tone -t 2 @h264 @aac @exact -movflags +faststart valid.mp4

    # 6 s render source: a white frame and a 1 kHz beep start together at 0,1,2,3,4,5 s (sync markers)
    Invoke-Ffmpeg -f lavfi -i "$video,drawbox=x=0:y=0:w=iw:h=ih:color=white:t=fill:enable='eq(mod(n\,30)\,0)'" `
        -f lavfi -i "aevalsrc='if(lt(mod(t\,1)\,1/30)\,sin(2*PI*1000*t)\,0)':s=48000" `
        -t 6 @h264 @aac @exact -movflags +faststart render-6s.mp4

    # 6 s low-volume source (F-003): a tone, digital silence from exactly 1 s to 4 s, then the tone again
    Invoke-Ffmpeg -f lavfi -i $video -f lavfi -i "aevalsrc='if(between(t\,1\,4)\,0\,0.5*sin(2*PI*440*t))':s=48000" `
        -t 6 @h264 @aac @exact -movflags +faststart quiet-gap.mp4

    # Allowed, but the subtitle stream is reported and not kept
    $srt = Join-Path $tmp 'cap.srt'
    Set-Content -Path $srt -Value "1`n00:00:00,000 --> 00:00:01,500`nSample caption`n" -NoNewline
    Invoke-Ffmpeg -f lavfi -i $video -f lavfi -i $tone -i $srt -map 0:v -map 1:a -map 2:s -t 2 `
        @h264 @aac '-c:s' mov_text @exact with-subtitles.mp4

    # Unsupported: each file breaks exactly one rule
    Invoke-Ffmpeg -f lavfi -i $video -f lavfi -i $tone -t 2 '-c:v' mpeg4 @aac @exact video-mpeg4.mp4
    Invoke-Ffmpeg -f lavfi -i $video -f lavfi -i $tone -t 2 @h264 '-c:a' libmp3lame @exact audio-mp3.mp4
    Invoke-Ffmpeg -f lavfi -i $video -t 2 @h264 @exact no-audio.mp4
    Invoke-Ffmpeg -f lavfi -i $video -f lavfi -i $tone -f lavfi -i 'sine=frequency=880:sample_rate=48000' `
        -map 0 -map 1 -map 2 -t 2 @h264 @aac @exact two-audio-tracks.mp4
    Invoke-Ffmpeg -f lavfi -i 'testsrc2=size=320x180:rate=25' -f lavfi -i $tone -t 2 @h264 @aac @exact fps-25.mp4
    # Variable frame rate: every frame for 1 s, then every third frame
    Invoke-Ffmpeg -f lavfi -i "$video,select='lt(n\,30)+not(mod(n\,3))'" -f lavfi -i $tone -t 2 `
        -fps_mode passthrough @h264 @aac @exact vfr.mp4
    Invoke-Ffmpeg -f lavfi -i 'testsrc2=size=2560x1440:rate=30' -f lavfi -i $tone -t 1 @h264 @aac @exact res-1440p.mp4
    Invoke-Ffmpeg -display_rotation 90 -i valid.mp4 -c copy @exact rotated-90.mp4
    Invoke-Ffmpeg -i valid.mp4 -c copy -output_ts_offset 1 @exact start-offset.mp4
    # Container: the same streams under an .mp4 name. MP4 with brand mp42 is supported; QuickTime (brand
    # 'qt  ') and Matroska are other containers and are refused.
    Invoke-Ffmpeg -i valid.mp4 -c copy @exact -brand mp42 mp42.mp4
    Invoke-Ffmpeg -i valid.mp4 -c copy @exact -f mov quicktime.mp4
    Invoke-Ffmpeg -i valid.mp4 -c copy @exact -f matroska matroska.mp4
    # 601 s, just over the 600000 ms cap; tiny picture keeps it under 1 MB
    Invoke-Ffmpeg -f lavfi -i 'color=c=gray:size=64x36:rate=30' -f lavfi -i 'anullsrc=r=48000:cl=mono' -t 601 `
        @h264 '-c:a' aac '-b:a' 16k @exact over-10-minutes.mp4

    # Spoken test recording for transcription (F-002): Windows' built-in synthetic voice, no real person.
    # Two takes of the same line, like a creator recording a retake.
    Add-Type -AssemblyName System.Speech
    $voice = New-Object System.Speech.Synthesis.SpeechSynthesizer
    $voice.Rate = -1
    $speech = Join-Path $tmp 'speech.wav'
    $voice.SetOutputToWaveFile($speech)
    $voice.Speak('Hello, this is take one. Today we learn about recursion. Hello, this is take two. Today we learn about recursion, step by step.')
    $voice.Dispose()
    Invoke-Ffmpeg -f lavfi -i 'color=c=gray:size=320x180:rate=30' -i $speech -shortest @h264 @aac @exact -movflags +faststart speech.mp4

    # Not usable media
    Set-Content -Path not-media.mp4 -Value 'This is a text file with an .mp4 name.' -NoNewline
    # Index at the end (no faststart); keeping only the first 4 KiB leaves no usable index
    $endIndex = Join-Path $tmp 'end-index.mp4'
    Invoke-Ffmpeg -i valid.mp4 -c copy @exact $endIndex
    [IO.File]::WriteAllBytes((Join-Path $PSScriptRoot 'truncated.mp4'), [IO.File]::ReadAllBytes($endIndex)[0..4095])

    Write-Host "Fixtures written to $PSScriptRoot"
}
finally {
    Remove-Item -Recurse -Force $tmp
}
