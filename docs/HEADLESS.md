# Headless mode (Raspberry Pi, Grafana, MQTT)

`klemme15 serve` connects to the car and publishes its live data, with no window. Leave a cheap Raspberry Pi (or any Linux box) plugged into the OBD port with a K+DCAN cable and read the car from your phone, a Grafana dashboard or a home server. It is **read-only**: it never writes to the car.

```bash
klemme15 serve --port /dev/ttyUSB0 --vehicle E9x --model 335i
```

## Which Raspberry Pi

Use a Pi 3, 4, 5 or Zero 2 W with the 64-bit Raspberry Pi OS, and the `linux-arm64` download. Every release is started on a 64-bit ARM computer before it goes out, but nobody has confirmed it on a Raspberry Pi with a car yet, so [a report helps](https://github.com/Expos-AI/Klemme15/issues/new/choose).

Unzip it on the Pi and try the demo car first:

```bash
unzip Klemme15-v*-linux-arm64.zip
sudo mv Klemme15-v*-linux-arm64 /opt/klemme15
chmod +x /opt/klemme15/cli/klemme15
/opt/klemme15/cli/klemme15 serve --demo
```

If it stops with a message about ICU, install it with `sudo apt install libicu-dev`.

The original Pi Zero, Zero W and Pi 1 have an older processor that .NET, which Klemme15 is built on, doesn't support. One of those can still pass the cable on over Wi-Fi with ser2net, with Klemme15 running on your laptop ([how](CABLE.md)).

## Before you leave it plugged in

- The dashboard has no password. Anyone on the same network can open it: use it only on a network you trust.
- Reading keeps the car awake. While `serve` polls, the car's modules stay awake and draw current. Stop it (or unplug) when the car is parked, or the battery will run flat.
- MQTT passwords: `--mqtt-pass` is part of the command line, which other users of the same computer can see in the process list. Set it in the `KLEMME15_MQTT_PASS` environment variable instead, and give Klemme15 its own broker account that can only publish to its topic.
- The phone dashboard needs iOS 14.5 or newer, or any current Android browser.

## HTTP

A small web server runs on port 8080 (change it with `--http`):

- `http://<pi>:8080/`: the **phone dashboard**: big gauges (engine speed, coolant, speed, battery), a tile with a sparkline for every value, warnings when the engine runs hot, the alternator isn't charging or the fuel trims drift, and a Faults tab that reads the engine's fault memory sorted by priority. It has °C/°F and km/h/mph settings and a dark or light theme, and "Add to Home Screen" makes it a full-screen app. It only reads. It's in the language `serve` runs in: English, German, Bulgarian or Russian. A Pi is usually set to English, so add `--language de` (or `bg`, `ru`) for another one.
- `http://<pi>:8080/classic`: the original one-table page, for very old browsers.
- `http://<pi>:8080/info`: the car name, poll interval and the list of values being published.
- `http://<pi>:8080/live.json`: the latest values as JSON. Web pages from other sites can't read it unless you start with `--cors`, so a page someone opens on the same network can't read your car:
  ```json
  { "time": "...", "values": { "rpm": { "value": 820, "unit": "rpm", "name": "Engine speed", "label": "Engine speed", "unitLabel": "rpm" }, ... } }
  ```
  `name` and `unit` are the same in every language. `label` and `unitLabel` are in the language `serve` runs in.
- `http://<pi>:8080/faults`: the current faults with their triage priority. `state`, `priority` and `advice` are always in English; the description, `stateLabel` and `priorityLabel` follow the language.
- `http://<pi>:8080/health`: read count, error count, the last error and the last problem with the MQTT broker, for monitoring.

The server answers when you open it by its address (`192.168.1.20`), a name without a dot (`raspberrypi`) or a home network name (`raspberrypi.local`, `.lan`, `.home`, `.home.arpa`, `.internal`, `.fritz.box` and similar). Any other name gets a refusal, because a web page elsewhere could point its own name at your Pi to read your car. If you open the dashboard by a name of your own, pass it: `--host car.example.org` (several with commas).

On Windows only an administrator may serve other devices, so without that Klemme15 serves this computer only and says so when it starts, with the command that allows it for good.

Choose the values with `--pids` (default: rpm, speed, coolant, iat, load, throttle, fuel trims, MAF, voltage) and the poll rate with `--interval` (seconds).

### The dashboard's source

The dashboard is a small React app in `web/dashboard`. Its built files are committed in `src/Klemme15.Dashboard/wwwroot` and embedded in Klemme15, so building Klemme15 never needs Node. To change it:

```bash
cd web/dashboard
npm ci
npm run build   # type-checks, then writes src/Klemme15.Dashboard/wwwroot/
```

CI rebuilds it and fails if the committed files are out of date.

## MQTT

Add `--mqtt <host[:port]>` to publish each value to an MQTT broker (Mosquitto, Home Assistant, Node-RED):

```bash
klemme15 serve --port /dev/ttyUSB0 --mqtt 192.168.1.10 --mqtt-topic car/e90
# publishes car/e90/rpm, car/e90/coolant, ...
```

`--mqtt-user` and `--mqtt-pass` (or the `KLEMME15_MQTT_PASS` environment variable) set credentials. Klemme15 publishes at QoS 0 and sends a keep-alive ping when there has been nothing new for 30 seconds. If the broker can't be reached or restarts, readings and the dashboard carry on and Klemme15 connects again every 10 seconds. The MQTT client is built in, so no extra software is needed on the Pi.

## Grafana

Point a JSON or MQTT data source at the Pi. For Grafana's Infinity (JSON) plugin, use `http://<pi>:8080/live.json` and map `values.rpm.value` and so on. For MQTT, subscribe to `klemme15/#`.

## Running it on boot

A systemd service keeps it running:

```ini
[Unit]
Description=Klemme15 live data
After=network.target

[Service]
ExecStart=/opt/klemme15/cli/klemme15 serve --port /dev/ttyUSB0 --vehicle E9x --mqtt 192.168.1.10
Restart=always
User=pi

[Install]
WantedBy=multi-user.target
```
