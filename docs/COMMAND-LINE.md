# Command line

The `klemme15` command-line tool ships in the `cli/` folder of every download. It covers what the app does, for scripts, a small Linux computer or a quick look without the window. There's a download for 64-bit Windows, macOS, Linux and [Raspberry Pi](HEADLESS.md#which-raspberry-pi). Run `klemme15 --help` for every option.

The tool speaks English, German, Bulgarian and Russian (the last two in beta) and follows your computer's language. `--language en`, `de`, `bg` or `ru` chooses one, and the `KLEMME15_LANGUAGE` environment variable does the same for every run. Commands, options, exit codes and the names inside CSV and JSON files don't change with the language. In a script that reads the tool's messages, pass `--language en`.

```bash
klemme15 ports                                   # find the cable
klemme15 scan --vehicle E9x --port COM3 --report scan.html
klemme15 live --vehicle E46 --port /dev/ttyUSB0 --pids rpm,coolant,stft1,ltft1 --csv drive.csv
klemme15 faults --module DME --model 318i --port COM3   # your model narrows down what a fault means
klemme15 readings --module DME --port COM3 --ediabas "C:\ISTA\Ediabas\Ecu" --filter lambda
klemme15 clear --module DME --port COM3
klemme15 clear --all --port COM3                # every module: faults and Shadow / Info memory
klemme15 service                                 # list service functions
klemme15 service battery-registration --port COM3 --experimental
klemme15 service service-reset --item oil --port COM3 --ediabas "C:\ISTA\Ediabas\Ecu" --experimental
klemme15 scan --demo --vehicle E9x --model 335i # try it without a car
klemme15 scan --port COM3 --forum                # summary for a forum post, VIN removed
klemme15 test fuel-trims --port COM3             # guided test with a verdict (klemme15 test lists them all)
klemme15 serve --port rfc2217://192.168.4.1:2217 --mqtt 192.168.1.10   # headless, over Wi-Fi
klemme15 scan --port COM3 --snapshot car.k15 --note "Rough idle when warm"   # a snapshot others can open
klemme15 open car.k15 --report car.html          # read a snapshot someone shared
klemme15 diff before.k15 after.k15              # what changed between two snapshots (add --report out.html)
klemme15 coding --module FRM --port COM3 backup  # back up a module's coding (no BMW data needed)
klemme15 scan --port COM3 --record drive.k15log  # record the whole session (it contains the VIN)
klemme15 scan --replay drive.k15log              # play it back later, without the car
klemme15 recording drive.k15log --text           # what a recording holds, request by request
klemme15 decode --map my-map.json --recording drive.k15log   # apply a community reading map to a recording
klemme15 capture capture.json                    # check a shared service capture and print its recipe
klemme15 mapped --module DME --port COM3                     # read values with the maps that come with Klemme15, or your own: --map my-map.json (read-only)
klemme15 explore --module DME --port COM3 --minutes 15      # find where a value sits, for a new reading map (read-only)
klemme15 discover --port COM3                    # look for modules the database doesn't list
klemme15 scan --port COM3 --log traffic.txt      # save the cable traffic for a bug report (VIN removed)
```

What you type is checked before anything is sent to the car: an unknown command, option, module or test, or an option without its value, stops there and says what's wrong. If a value itself starts with `--`, write it as `--note=--text`.

| Exit code | Meaning |
|---|---|
| 0 | Done |
| 1 | It didn't work, no module answered, nothing was changed because you said no or a check failed, or `mileage` found figures that don't add up |
| 2 | The command was typed wrong or needs another option |
| 3 | A guided test found a problem |
| 130 | Stopped with Ctrl+C |

## Commands that change the car

- `clear` reads each module again straight after clearing it, and lists the faults that are there again already. It says so if the module kept its background (Shadow / Info) entries or couldn't be read again.
- `coding ... set` and `coding ... restore` need `--experimental`. They save a backup first, never over an older one, in the `coding-backups` folder the app uses, so the app's Coding page lists it too. The battery, the engine and the module are checked again after the backup, right before writing. `--out` chooses another folder or a new file for the backup `set` makes.
- `service` measures the car again after your last answer, and doesn't start if the engine was started or the battery dropped meanwhile.
- `job` runs reading jobs straight away. A job that writes or drives something needs `--experimental`, asks you to confirm, and checks the battery first. Klemme15 must be able to tell which module the file belongs to, so pass `--vehicle`.
- If the cable or the computer stops in the middle of one of these, Klemme15 says what to do, then and the next time you connect with the app or the command line. `klemme15 dismiss` removes the note once you've dealt with it.

`KLEMME15_HOME` (an environment variable) puts Klemme15's own `Klemme15` folder inside another folder, for example when it runs as a service.

`--vehicle` takes the car family: E46, E39, E53, E38, E85, E83 and E36 (K-line; the E83 and E36 are betas), or E9x, E8x, E60, E70, E84 and E89 (D-CAN). `klemme15 vehicles` lists each family's models and modules. Without `--vehicle`, Klemme15 assumes E9x.

BMW's own fault texts (optional, see [FAULT-DATA.md](FAULT-DATA.md)):

```bash
klemme15 db download                             # fetch bmw-unified-db from its GitHub release (13 MB)
klemme15 code E9x.DSC 5E1A --model 325i          # what does a code mean on a given model?
klemme15 scan --port COM3 --ecu "C:\ISTA\Ediabas\Ecu"   # or read texts from your own ISTA/INPA files
```

Two folder options, both pointing at the `Ecu` folder of your EDIABAS, INPA or ISTA install:

- `--ediabas <folder>` runs BMW's jobs from those files (EDIABAS mode; on a Mac or Linux, a copy of the Ecu folder and a port like /dev/ttyUSB0): every module's readings, service functions, and `klemme15 job D_0012 IDENT --ediabas C:\EDIABAS\Ecu --port COM3` for any job, except the ones Klemme15 never runs (flashing, keys and the immobiliser, mileage changes, key module writes).
- `klemme15 mileage --odometer 152000 --miles --ediabas C:\EDIABAS\Ecu --port COM3` reads the mileage every module remembers and compares it with the odometer. It exits with 1 when the figures don't add up. Without `--ediabas` it uses the fault and dash message records, plus the engine computer's count where Klemme15's own engine tables list it.
- `--ecu <folder>` only reads BMW's fault texts from those files, on any system.

Session recordings are explained in [RECORDINGS.md](RECORDINGS.md), reading maps in [READING-MAPS.md](READING-MAPS.md), and service captures in [CAPTURES.md](CAPTURES.md).

For running Klemme15 unattended with a phone dashboard and MQTT, see [HEADLESS.md](HEADLESS.md).
