# Architecture

Klemme15 is split so that each layer can be tested without the one below it, and so that the protocol stack never depends on BMW files.

## Projects

| Project | Depends on | Purpose |
|---|---|---|
| `Klemme15.Core` | nothing | Models (`EcuDefinition`, `Fault`, `EcuScanResult`...), `IDiagnosticBackend`, `VehicleScanner`, `ReportWriter`, `TrafficLog` |
| `Klemme15.Protocols` | Core | Framing (KWP2000/BMW-FAST, DS2, ISO 9141-2), channels, OBD-II PIDs, `NativeBackend`, `VirtualCar` simulator, session recording and playback (`Recording`: the `.k15log` format, a recording transport and a replay transport) |
| `Klemme15.Data` | Core | The open database (embedded JSON) plus per-user overrides |
| `Klemme15.Serial` | Protocols | `SerialPortTransport` for the real K+DCAN cable, port discovery |
| `Klemme15.Ediabas` | Core, EdiabasLib | `EdiabasBackend`: runs the user's SGBDs, on every OS (confirmed on a car on Windows) |
| `Klemme15.EdiabasCore` | | EdiabasLib built for every OS, used by `Klemme15.Ediabas` |
| `Klemme15.DataImport` | Core, Data | Optional import of the bmw-unified-db download (SQLite) |
| `Klemme15.Dashboard` | Core | `klemme15 serve`: the phone dashboard web server and MQTT publisher |
| `Klemme15.Cli` | all above | Command-line tool |
| `Klemme15.App` | all above | Avalonia desktop app (MVVM) |
| `src/Shared` | | `BackendFactory`, compiled into App and CLI |

## The layers

**Transport** (`ITransport`): a byte pipe with baud/parity, break, DTR/RTS and the DSR ignition line. Synchronous on purpose, because K-line init timing is measured in milliseconds. `LoggingTransport` wraps any transport and feeds the traffic log.

**Channels** speak one protocol each:

- `BmwFastChannel`: KWP2000 over D-CAN at 115200 baud. The K+DCAN cable turns these serial frames into CAN. Handles "response pending" (7F xx 78), "busy, repeat the request" (7F xx 21) and echo, and only accepts an answer to the request it sent. E60 family cars built before March 2007 speak the same over the K-line (`KLineFast`): DTR on, no broadcast because all modules share one wire, and only read requests are let through. The line settings come from [recordings on a 2007 E61](https://github.com/uholeschak/ediabaslib/issues/244), and [bimmer-bridge](https://github.com/Ryun1/bimmer-bridge) reads a 2005 E61 the same way.
- `Ds2Channel`: BMW DS2 on the K-line, 9600 baud 8E1, with busy-retry and echo filtering. Like `BmwFastChannel`, it uses `RequestPacer`: a read that got lost right after another answer is asked once more, and a car that keeps losing them gets a short pause between requests. Writes and commands are never repeated on silence. `RequestKwp` sends KWP2000 on the same line (`B8 target F1 length data xor`, no wake-up), for modules that don't answer DS2: the E46's MS45 at 12 and MK60 at 29 (`kwpAddress` in `modules.json`, [#52](https://github.com/Expos-AI/Klemme15/issues/52)). The format was checked against [BMWeb](https://github.com/dader34/BMWeb), [felkod](https://github.com/estridell/felkod/pull/11), [E46Track](https://github.com/tomicooler/E46Track) and [DS2PlusPlus](https://github.com/inferiorhumanorgans/DS2PlusPlus).
- `KLineObdChannel`: generic OBD-II at 10400 baud. ISO 14230 fast init first, then ISO 9141-2 5-baud init. Keeps the session alive, and re-initialises after DS2 has used the line or when the engine computer has dropped the session (starting the engine can do that).

**Backends** (`IDiagnosticBackend`) turn "identify / read faults / clear / live data" into channel calls. Each backend serialises access with a semaphore because there is one physical bus.

- `NativeBackend` picks a channel per module from its `BusProtocol` and the cable mode.
- `EdiabasBackend` resolves an SGBD for the module (from `sgbd` in the database, or the `D_00xx` convention), then runs `IDENT`, `FS_LESEN`, `FS_LOESCHEN` or any job.

**Scanner** (`VehicleScanner`): identify each module with a short timeout; only modules that answer get their fault memory read. That is what keeps a quick test fast. Cancellation is honoured between and during requests.

## Adding a vehicle

1. Add modules to `src/Klemme15.Data/db/modules.json` (address, protocol, SGBD names).
2. Add the family to `vehicles.json` with the cable switch position.
3. Optionally add a `VirtualCar` profile and a test.

## Adding a protocol (e.g. ENET for F-series)

Write a transport (TCP) and a channel (HSFZ/UDS), then either extend `NativeBackend` or add a new backend. The scanner, app and reports should need few changes.

## Testing without a car

`FuzzTests.cs` treats the car as hostile: random and damaged frames for each parser, random payloads for each reply decoder, and a simulated car that answers every request with something wrong. Add a case there when you add a parser or a decoder.


`VirtualCar` implements `ITransport` and answers like real ECUs, including K-line echo, fast init, DS2 and BMW-FAST. Every test and the app's demo mode use it. When you capture traffic from a real car, turn it into a test so regressions are caught.
