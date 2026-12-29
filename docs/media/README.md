# Website clips

The clips on the website, made from the reel's `clean/` clips (run the **reel** workflow, then take them from the
`reel` branch). Each is the app picture only (the 1080 x 1350 area under the caption bar), scaled to 720 x 900,
without sound:

```bash
ffmpeg -i clean/01-quick-test.mp4 -vf "crop=1080:1350:0:290,scale=720:900:flags=lanczos" -an \
  -c:v libx264 -preset slow -crf 27 -pix_fmt yuv420p -movflags +faststart quick-test.mp4
ffmpeg -ss 11.5 -i quick-test.mp4 -frames:v 1 -q:v 4 quick-test.jpg     # the poster: a frame that shows the point
```

The `learn/` folder holds the video tutorials. They're made by [tools/Klemme15.Tutorials](../../tools/Klemme15.Tutorials/README.md).

Every clip shows a demo car, and the page names it under each one ("Demo E46 330i", "Demo E39 540i, sped up"). The clips use different models on purpose, so visitors see their own kind of car: each reel scene picks its car with `EnsureDemo("<model id>")` in tools/Klemme15.Reel/Program.cs. Live values on the car drawing need a D-CAN car.
