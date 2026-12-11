# Live data

The Live data page graphs engine values as they change, records them to CSV and hands a recording to the Analyse page. It starts with the standard engine values (rpm, temperatures, load, fuel trims, voltage, speed). You can add any other value the engine computer reports.

If the car stops answering while live data runs (a loose plug, the ignition off, a failing cable), Klemme15 says so after a few seconds instead of looking frozen ([more](CABLE.md#when-the-car-goes-quiet)).

## Adding a value

Type what you're after in the box under the list of values, like knock, VANOS, oil temperature or boost. Klemme15 searches the engine computer's own list of values by their English name, their group and BMW's own name, and shows what matches. Press **Add** and the value joins the list, ticked, and is read and recorded with the rest. **Remove** takes it off again.

Added values are kept for next time, in Klemme15's settings on your computer. Nothing is sent anywhere.

You can also add any value from the Readings page (**Add to Live data** next to it), and in EDIABAS mode any numeric result on the Expert page. Either one shows up on the Live data page straight away.

What there is to add depends on the engine computer. Whether yours reports knock values, VANOS targets or boost depends on its version, so search and see.

## What it needs

- D-CAN cars (2006 on, E60 and E87 families from March 2007): the engine computer's list of values. Press **Add engine readings** in the Garage once (a free download, no BMW files needed) and connect again. Run the quick test first if Klemme15 asks for it, so it knows which version your engine computer is.
- EDIABAS mode (Windows, your own BMW files): every module's values, from your files.
- K-line cars (E46 and older) without BMW files: the standard OBD-II values only. The engine computer's own values need EDIABAS mode.
- The demo cars have a few made-up values to try it with.

## Status

Reading the engine computer's values without BMW files has been confirmed on a 2006 E90 325i (372 values read from its MSV70). Adding them to the Live data page is new in 0.99.48 and is pending field validation. If you try it, a [test drive report](https://github.com/Expos-AI/Klemme15/issues/new?template=beta-report.yml) with your car and the values you added helps.

Everything on this page only reads. Adding a value never changes anything on the car.
