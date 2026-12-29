# Video tutorials

Records the videos on the [tutorials page](https://expos-ai.github.io/Klemme15/learn/): one short video per task, with
the steps written next to the app. It's the real app on its demo cars. Every click and every typed word goes through the
app's own window, so a lesson that names a button the app doesn't have fails instead of showing something untrue.

- `Lessons.cs`: what each video says and does. `S.Step("...")` shows a step and waits until it can be read.
- `Stage.cs`: the picture (steps, app, pointer, zoom) and the clicking.
- `Dialogs.cs`: drawings of the computer's own open and save windows, which can't be recorded.
- `Slides.cs`: the cable drawing and the command line. The commands really run.
- `finish.sh`: makes the small video, the poster and the steps for the website.
- `pages.py`: writes `docs/learn/index.html` and `docs/TUTORIALS.md` from the steps in `docs/media/learn`.

Checking a lesson quickly, without a video (one picture per step, no ffmpeg needed):

```bash
dotnet build src/Klemme15.Cli
dotnet run --project tools/Klemme15.Tutorials -- pictures --stills --only quick-test,faults
```

Making the videos: change a lesson and push, or run the **tutorials** workflow (with lesson ids to redo only those).
Look at the videos in its artifacts, copy the files into `docs/media/learn`, run `python3 tools/Klemme15.Tutorials/pages.py`
and push. When a button or a page changes, redo the lessons that show it.
