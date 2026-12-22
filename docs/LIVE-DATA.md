# Live data

The Live data page graphs engine values as they change, records them to CSV and hands a recording to the Analyse page. It starts with the standard engine values (rpm, temperatures, load, fuel trims, voltage, speed). You can add any other value the engine computer reports.

If the car stops answering while live data runs (a loose plug, the ignition off, a failing cable), Klemme15 says so after a few seconds instead of looking frozen ([more](CABLE.md#when-the-car-goes-quiet)).

## Adding a value

Type what you're after in the box under the list of values, like knock, VANOS, oil temperature or boost. Klemme15 searches the engine computer's own list of values by their English name, their group and BMW's own name, and shows what matches. Press **Add** and the value joins the list, ticked, and is read and recorded with the rest. **Remove** takes it off again.

Added values are kept for next time, in Klemme15's settings on your computer. Nothing is sent anywhere.

You can also add any value from the Readings page (**Add to Live data** next to it), and in EDIABAS mode any numeric result on the Expert page. Either one shows up on the Live data page straight away.

What there is to add depends on the engine computer. Whether yours reports knock values, VANOS targets or boost depends on its version, so search and see.

## Presets

Tick the values you want, type a name under **Presets, formulas and a wideband** (like "N52 VANOS") and press **Save ticked values**. Next time, pick it from **Load a preset** and exactly those values are ticked. Values this connection doesn't have are left out, and Klemme15 says how many.

## Formulas

A formula works a value out from others on every update, and it's graphed and recorded like any other value. Put the other values' names in braces exactly as the page shows them, for example:

- `{Wideband lambda} * 14.7` for an air-fuel ratio
- `{Intake manifold pressure} - {Barometric pressure}` for boost
- `round({Engine speed} / 1000, 1)` for rpm in thousands

Values are in the car's own units (°C, kPa, km/h), even if the page shows US units. Numbers, `+ - * / ^`, brackets and `abs`, `min`, `max`, `round`, `sqrt` and `avg` work; nothing else, so a formula someone shares with you can only do arithmetic. A ticked formula reads the values it needs even if they aren't ticked.

## Wideband

A wideband controller that prints its reading as text over USB or serial can be logged on the same timeline as the car. Plug it into its own port (not the car's cable), pick the port, and press **Connect wideband**: **Wideband lambda** and **Wideband AFR** join the list, ticked.

- AEM X-Series gauges send their reading at 9600 baud, one value per line, as AFR or lambda depending on the gauge's display mode ([AEM's 30-0300 manual](https://www.manualslib.com/manual/1273740/Aem-30-0300.html?page=11)). Leave the other settings as they are.
- A 14Point7 Spartan 3 sends a reading when asked: type `G` in **Send first** ([14Point7's forum](https://14point7.discoursehosting.net/t/reading-lambda-over-usb-serial/131)).
- For diesel, set the fuel's ratio to 14.5.

Innovate (MTS) and PLX controllers use binary formats that aren't read yet. Wideband logging is new in 0.99.51 and hasn't been tried with a controller yet, so please report how it goes with yours.

## Normal values

Under some values a line says what a healthy car shows, and when: coolant temperature with the engine warm, battery voltage after the car has rested. Hover it for the source. These come only from published sources, listed in `src/Klemme15.Data/db/normal-values.json`, and a value with no published figure for your engine gets no line. So far that's the coolant temperature on the M52TU and M54 (BMW's MS42/MS43 training document: about 110 °C at light load, down to about 103 °C under high load), the N52 (BMW's N52 training document: targets from 112 °C at light load down to 80 °C at full power) and the N55 (BMW's N55 training document: 108 °C down to 90 °C), and a rested battery on every car (BMW's battery training document: 12.65 V or more is fully charged, below 12.45 V it needs charging). Klemme15 doesn't mark a reading as wrong, because a cold engine or a running alternator reads differently from the conditions the line names. If the coolant reads a flat 80 °C, that can be the engine computer's stand-in value for a failed sensor (same MS42 document).

If you know a published figure for your engine, open an issue with the source.

## Comparing runs on the Analyse page

Open a recording on the Analyse page and tick up to four values under **Over time**. Each has its own scale. Scroll to zoom, drag to move along, click to move the cursor (the readouts above follow it) and double-click to see the whole recording. **Compare with another recording...** lays a second recording over the first, dashed and lined up at the start, for before and after a change.

## What it needs

- D-CAN cars (2006 on, E60 and E87 families from March 2007): the engine computer's list of values. Press **Add engine readings** in the Garage once (a free download, no BMW files needed) and connect again. Run the quick test first if Klemme15 asks for it, so it knows which version your engine computer is.
- EDIABAS mode (your own BMW files): every module's values, from your files.
- K-line cars (E46 and older) without BMW files: the standard OBD-II values. The MS42 engine computer (part 7500255, early M52TU engines), which doesn't answer OBD-II, also gives eight of its own values over DS2, marked "(DS2)". The positions come from DS2PlusPlus. In a log from a running engine (issue #40) they behave as they should: about 1,030 rpm after a cold start settling to 760 rpm, the coolant warming steadily, about 14.2 V running. They still need comparing with the rev counter and temperature gauge. Other engine computers' own values need EDIABAS mode.
- The demo cars have a few made-up values to try it with.

## Status

Reading the engine computer's values without BMW files has been confirmed on a 2006 E90 325i (372 values read from its MSV70). Adding them to the Live data page is new in 0.99.48 and is pending field validation. If you try it, a [test drive report](https://github.com/Expos-AI/Klemme15/issues/new?template=beta-report.yml) with your car and the values you added helps.

Everything on this page only reads. Adding a value never changes anything on the car.
