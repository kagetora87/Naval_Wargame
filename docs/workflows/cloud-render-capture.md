# Cloud render capture (no GPU)

Use when a cloud session needs in-game screenshots or a video of the game for a look review.
The cloud has no GPU, so Godot renders through Mesa's software Vulkan driver (llvmpipe) at ~1 fps.
Frame rates measured this way are meaningless; real FPS checks happen on Takeru's PC.

## Setup (once per container)

```bash
mkdir -p ~/tools && cd ~/tools
curl -sSL -o g.zip https://github.com/godotengine/godot/releases/download/4.7.2-stable/Godot_v4.7.2-stable_mono_linux_x86_64.zip
unzip -q g.zip && rm g.zip
apt-get install -y mesa-vulkan-drivers dotnet-sdk-8.0
export GODOT=~/tools/Godot_v4.7.2-stable_mono_linux_x86_64/Godot_v4.7.2-stable_mono_linux.x86_64
export VK_ICD_FILENAMES=/usr/share/vulkan/icd.d/lvp_icd.json
```

## Build and import

```bash
dotnet build                                       # C# scripts
$GODOT --path . --headless --editor --quit-after 200  # imports .glsl compute shaders and assets
```

On Takeru's Windows PC (real GPU), the headless import crashed (exit 5) while importing
`assemble.glsl`. There, import with the GPU instead: `Godot_..._console.exe --path . --import`
(no `--headless`), deleting any half-written files in `.godot/imported` first.

## Screenshots

The test scene has a scripted shot list (`RunCapture` in `scenes/OceanTest.cs`). Each run quits by itself.

```bash
timeout 600 xvfb-run -a -s "-screen 0 1920x1080x24" $GODOT --path . --resolution 1920x1080 -- --capture <tag>
```

Shots land in `captures/<tag>_*.png` (git-ignored). Use a new tag every round. Copy the ones for Takeru
to the project Library with new file names.

## Flythrough video

Movie Maker mode renders every frame at a fixed timestep, so the slow software GPU does not affect
the result (~3 s per 1080p frame, so 20 s at 30 fps is about 30 minutes; run it in the background).

```bash
xvfb-run -a -s "-screen 0 1920x1080x24" $GODOT --path . --write-movie /tmp/movie/f.png --fixed-fps 30 -- --flythrough
ffmpeg -framerate 30 -i /tmp/movie/f%08d.png -c:v libx264 -pix_fmt yuv420p -crf 18 flythrough.mp4
```

The camera path is `FlyKeys()` in `scenes/OceanTest.cs`.

## Review

Before showing Takeru, have a fresh Fable 5.2 critic review the captures against the reference
(images, reference and bar only, up to 2 passes) and act on findings a player would notice.
