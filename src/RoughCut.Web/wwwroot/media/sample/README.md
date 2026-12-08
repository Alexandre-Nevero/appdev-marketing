# Sample media

These files are the sample shown on the landing page and in the `/demo` walkthrough. They are not
user recordings, and nothing in Cutlist processes or exports them as part of a real project.

## Source

- NASA Scientific Visualization Studio page: <https://svs.gsfc.nasa.gov/14934>
- Original file:
  <https://svs.gsfc.nasa.gov/vis/a010000/a014900/a014934/Kelsey_Young__SOTs_Artemis_II_1.mp4>
- Speaker: Dr. Kelsey Young, Artemis II Lunar Science Lead.
- Excerpt: reel range 00:00:09.950 to 00:01:14.230, output 64.314 s, 1280x720.
- The Artemis logo burned into the source is cropped out of every file here.

## Take reel

The seven clips in `reel/` are cut to 960x540 and encoded as H.264 (CRF 27) with AAC audio at 96k
and `+faststart`. Each poster is a frame from 1.0 s.

### Kelsey Young studio

All three come from [SVS 14934](https://svs.gsfc.nasa.gov/14934), file
`Kelsey_Young__SOTs_Artemis_II_1.mp4`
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

## Demo source

`demo-source.mp4` is the 9:12 source the `/demo` review, plan and export screens play. It is the
nine take files above concatenated and looped to 552 s, silent, scaled to 640x360, H.264 CRF 31.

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

Sample video: NASA (Artemis II interview reel, svs.gsfc.nasa.gov/14934, and ISS downlink interviews, NASA Image and Video Library). Used for education; NASA does not endorse Cutlist.
