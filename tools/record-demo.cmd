@echo off
rem Builds docs\images\demo.gif: renders a tour of the app headless with sample data, then encodes it with ffmpeg
rem (winget install Gyan.FFmpeg). Nothing from this PC appears in it.
setlocal
cd /d "%~dp0.."
set "FRAMES=%TEMP%\drivemedic-demo-frames"

dotnet run --project tools\DriveMedic.Demo -c Release -- "%FRAMES%"
if errorlevel 1 (
  echo Rendering the frames failed.
  exit /b 1
)

ffmpeg -y -loglevel error -framerate 10 -i "%FRAMES%\frame-%%04d.png" -vf "scale=960:-1:flags=lanczos,split[a][b];[a]palettegen=max_colors=128:stats_mode=diff[p];[b][p]paletteuse=dither=none:diff_mode=rectangle" docs\images\demo.gif
if errorlevel 1 (
  echo Encoding the GIF failed. Is ffmpeg installed?
  exit /b 1
)
echo Wrote docs\images\demo.gif
