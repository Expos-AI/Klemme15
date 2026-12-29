# Community reading maps

A reading map is a small JSON file that says where values sit in a module's reply: which request to send, which bytes and bits hold the value, and how to scale it. With a map, Klemme15 can show those values on a car without anyone's BMW files. The maps in [reading-maps](reading-maps) come with Klemme15: connect a car whose engine computer has one and its values are on the Readings page, in a group of their own at the top, and can be added to Live data.

Klemme15 uses such a map only when the module itself settles which version it is. That takes the fault database, a free download in the Garage. Without it, or when two versions are possible, nothing from a map is shown.

Status: the decoder is tested, and the first map comes from recordings of a real car ([MEV9N46L](reading-maps/MEV9N46L.json)). Reading a car with a map and recording one in the app are **pending field validation**.

## Help find more, without working anything out

On a D-CAN car, open **Readings** and press **Record for a new map**.

1. Start with a cold engine, best after a night parked, outside or somewhere well ventilated. Ignition on, engine off.
2. Press **Start recording**. For the first minute or two Klemme15 asks which data blocks the engine computer answers.
3. When it says it's recording, start the engine and let it idle for 15 minutes, with a few revs now and then. Stay with the car. You can open other pages meanwhile, but anything else that needs the cable waits.
4. Press **Save and share on GitHub** and attach the file to the form that opens, or save it and keep it.

Only read requests are sent. The file has the engine computer's answers, the coolant and intake air temperature and the engine speed over time, and a first line with your model and the engine computer's version and part number. An answer that spells out the VIN is left out. If the cable comes off, what was recorded is kept, and a recording you never saved is offered back the next time you open the page.

An oil temperature gauge or anything else you can read another way during the recording helps the most: write down a few values with the time.

## Rules

1. Maps describe reads, nothing else. Klemme15 refuses a map whose request isn't one of three read requests (`21`, `22`, `1A`). A map can't write to a module, drive a part, clear faults or reset anything.
2. Work it out on a car. Change something you can measure another way (engine speed, a switch, a temperature), record it, and see which bytes follow. Every value needs an `observed` note saying how you established it. Never copy offsets, names or scaling from BMW software or files: a map made that way isn't yours to share, and it won't be accepted.
3. Say which car. `confirmedOn` names the chassis, engine and year you saw it on. Other module versions may differ.

## Making one

1. Record a session while the value changes in a way you know: `klemme15 live --port COM3 --record idle.k15log`, or tick **Record my sessions** in the Garage ([recordings](RECORDINGS.md)).
2. List what was asked and answered: `klemme15 recording idle.k15log --text`.
3. Write the map, then check it against the recording: `klemme15 decode --map my-map.json --recording idle.k15log` prints each value with its time. Compare with what you measured.
4. Try your own file on the car: `klemme15 mapped --map my-map.json --module <id> --port COM3`.

`klemme15 decode --map my-map.json --reply "61 05 07 D0 80"` decodes a single reply.

## Finding where a value sits

The same recording can be made on the command line, for any D-CAN module: `klemme15 explore` also does the first part of the searching. It has been run on one car so far, an E91 318i ([what it found](#found-so-far)).

```
klemme15 explore --vehicle E9x --module DME --port COM3 --minutes 15
```

1. It asks the module for each local identifier from `21 01` to `21 FE` and keeps the ones it answers, asking twice when nothing comes back. That takes a minute or two. If it answers none, it says so: that module reads its values some other way, and exploring can't help there.
2. For the time you give (15 minutes unless you say otherwise, at most 60), it reads those identifiers over and over (a module with many of them takes several seconds per round), together with the coolant temperature, engine speed and intake air temperature over OBD-II. Start with a cold engine, let it idle, and rev it now and then. Ctrl+C stops early.
3. It saves everything to a `.csv` (no VIN; a first line starting with `#` says which car model and module version it's from, then the module's replies and the OBD-II values) and lists the bytes that moved with each reference value, best first, with the scale that fits them, for example `21 05  byte 3  r = 0.999  raw 91 -> 182  (fits as raw x 0.75 - 48)`.

What it lists are candidates. A byte that rose with the coolant could be the oil temperature, the module's own coolant or intake model, or anything else that warms up. Check a candidate against something you can measure another way (an oil thermometer on the dipstick, the oil level after topping up), then write the map with what you did in `observed`.

Only read requests are sent: `21` to the module you name, and the standard OBD-II reads to the engine.

## Found so far

From two 15-minute cold starts of an E91 318i (N46B20B, MEV9N46L engine computer), recorded and worked through by [idearis](https://github.com/idearis) in [issue #41](https://github.com/Expos-AI/Klemme15/issues/41). The second one, with 0.99.85, found 97 identifiers and got every one of its 19,303 answers.

| Request | First data byte | What it did | Probably |
|---|---|---|---|
| `21 55` | 82 to 159 | raw x 0.75 - 48: 13.5 to 71.25 °C, and all 267 readings agree with the coolant over OBD-II | coolant temperature, in the map |
| `21 50` | two bytes | raw x 0.25: follows the engine speed over OBD-II, on average within 5 rpm | engine speed, in the map |
| `21 51` | 109 to 70 | raw x 10: the same | engine speed in steps of 10, in the map |
| `21 54` | 82 to 90 | raw x 0.75 - 48: 13.5 to 19.5 °C, close to the intake air over OBD-II | intake air or a similar temperature, not confirmed |
| `21 5C` | 82 to 87 | raw x 0.75 - 48: 13.5 to 17.25 °C | the same kind of temperature, not confirmed |

To read those values on a car with this engine computer, open the Readings page, or run `klemme15 mapped --vehicle E9x --model 318i --module DME --port COM3`. Both need the fault database, as above.

No oil temperature or oil level showed up in either recording: nothing in the 97 identifiers warms up slower than the coolant. The car has an oil level sensor fault stored (2F9E), which could keep both from moving, or this engine computer gives them another way.

## The file

```json
{
  "maps": [
    {
      "module": "EXAMPLE1",
      "request": "21 05",
      "author": "your name or handle",
      "fields": [
        { "name": "Example speed", "unit": "rpm", "byte": 2, "bits": 16, "factor": 0.5,
          "observed": "Held the engine at 1,000 and 2,000 rpm by the rev counter; the value followed.",
          "confirmedOn": "chassis, engine, year" },
        { "name": "Example switch", "byte": 4, "bit": 7, "bits": 1,
          "observed": "Switched it on and off five times; the bit followed each time." }
      ]
    }
  ]
}
```

That example is made up to show the format; it isn't a real module or request.

| Field | Meaning |
|---|---|
| `module` | The module as Klemme15 names it (see `klemme15 vehicles`), or its version as the quick test shows it |
| `request` | The read request, as hex |
| `replyPrefix` | What a good reply starts with. Leave it out for the usual case: the request with 0x40 added to its first byte |
| `byte` | The value's first byte, counting from the start of the reply (the first byte is 0) |
| `bits` | How many bits the value has (1 to 32) |
| `bit` | Bits to skip at the low end (0 to 7); 0 for whole bytes |
| `signed`, `littleEndian` | For negative values, and for values stored low byte first |
| `factor`, `offset` | Shown value = raw value × factor + offset |

## Sharing

Open an issue with the map and the evidence: what you changed on the car and what the value did. See [CONTRIBUTING-DATA.md](CONTRIBUTING-DATA.md).
