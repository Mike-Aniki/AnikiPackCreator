Build-time inputs: ffmpeg.exe.gz and FFmpeg-LICENSE.txt.
Run Prepare-FFmpeg.ps1 from the project root. It reuses Tools/ffmpeg.exe and its license when present, otherwise downloads a ZIP.
Only the compressed executable and license are embedded; the original executable is not published.
The Creator decompresses FFmpeg into a temporary directory at first use.
Choose a build with loudnorm, libmp3lame, PCM encoders and supported audio decoders.
Keep exact build information and provide applicable notices and corresponding sources when redistributing. See https://ffmpeg.org/legal.html.
