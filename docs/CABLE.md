# The cable

Most "it won't connect" problems are the cable or its settings, not the car or the software. This page covers choosing one, setting it up, and what to do when no module answers.

## Which cable

A **K+DCAN USB cable with a K-line / D-CAN switch and an FTDI chip**, the kind sold for INPA and NCS Expert.

- The switch matters. K-line for the E46, E39, E53, E38, Z4 E85/E86, X3 E83 (to 2006), E36 and the E60 family built before March 2007; D-CAN for the E90 family and newer. On K-line cars the cable has to connect OBD pins 7 and 8, and on D-CAN cars it mustn't, which is what the switch does. Cheap cables without a switch often have pins 7 and 8 bridged permanently: they work on K-line cars and not on D-CAN cars.
- FTDI is what Klemme15 is tested with. Cables with other chips (CH340, PL2303, CP210x) can work on K-line cars, but their timing is less dependable.
- Used for every real-car test so far: the [AntiBreak K+DCAN cable with switch](https://www.amazon.com/dp/B079KC43WG). Klemme15 isn't affiliated with any seller.

## Check cable

In the Garage, pick your car and press **Connect to my car**, then choose the cable's port and press **Check cable**. It also runs by itself before every connection. It reads what your computer knows about the cable (nothing is sent to the car) and tells you:

| Finding | What it means | What to do |
|---|---|---|
| FTDI chip | A genuine-looking FTDI chip, as K+DCAN cables use. | Nothing. |
| Probably a cloned FTDI chip | Its serial number, A50285BI, is shared by a huge number of cloned chips. Many work fine; they're the usual cause of dropped connections. | Carry on; if connections drop, try a cable with a genuine FTDI chip. |
| Product ID 0000 | An FTDI driver from 2014 did this to counterfeit chips. | Use a different cable. |
| Not an FTDI chip | A CH340, PL2303 or CP210x chip. | Fine on many K-line cars; get an FTDI cable if it drops out. |
| Latency set to 16 ms | The cable waits up to 16 ms before passing data on, which slows every exchange and can cause timeouts. | Set it to 1 ms (below). |
| Port in use | Another program (INPA, Tool32, NCS Expert, a terminal) has the cable open. | Close it and try again. |

A clone can only be suspected from these signs, never proven. The latency can be read on Windows and Linux; macOS doesn't let apps read it.

Under the list it says when it last checked. Check cable looks at the cable and the port only, not the car, so a cable that passes can still sit on a car that doesn't answer: the quick test shows which modules do.

## Finding the port

- Windows: the cable shows up as a COM port (COM3, COM4…). Windows installs the FTDI driver by itself the first time you plug it in.
- Mac: it shows up as `/dev/cu.usbserial-…`, with Apple's built-in driver. Klemme15 lists only the `cu.` name: the matching `tty.` one waits for a signal the cable never sends, so it would hang.
- Linux: it shows up as `/dev/ttyUSB0`. If Klemme15 says Linux won't let it open the port, add yourself to the serial port group (`sudo usermod -aG dialout $USER` on Ubuntu, Debian and Fedora; `uucp` on Arch), then log out and back in.

If another program has the port open (INPA, ISTA, NCS Expert, a terminal), close it first: only one program can use the cable at a time.

## Set the latency to 1 ms

**Windows:** Device Manager → Ports (COM & LPT) → USB Serial Port (COMx) → Properties → Port Settings → Advanced → Latency Timer (msec): choose **1**, press OK, then unplug the cable and plug it back in.

**Linux:** `echo 1 | sudo tee /sys/bus/usb-serial/devices/ttyUSB0/latency_timer` (use your port's name). It resets when the cable is unplugged; a udev rule makes it permanent.

**macOS:** FTDI's own driver has the setting; Apple's built-in driver doesn't expose it. Klemme15 works with the default.

## No module answers

1. Switch position: K-line for the E46, E39, E53, E38, Z4 E85/E86, X3 E83 (to 2006), E36 and the E60 family built before March 2007; D-CAN for the E90 family and newer. Unplug, move the switch, plug back in.
2. Ignition: key position 2 (or Start once without the brake on push-button cars), engine off.
3. The right port: the cable's port, not a Bluetooth or built-in one. Press **Refresh** after plugging in.
4. Battery: below about 12 V many modules don't answer reliably. Put a charger on.
5. Pins 7 and 8: on a D-CAN car, if moving the switch changes nothing, the cable may have them bridged permanently. Try another cable.
6. Still nothing: save the traffic log (Log page) and [open an issue](https://github.com/Expos-AI/Klemme15/issues/new/choose).

## Everything but the engine answers

This is the reverse of the next section: the cable reaches pin 8 but not pin 7. It's what a 2005 E46 330i showed: one switch position reached the body modules and the brakes, the other only the engine ([#52](https://github.com/Expos-AI/Klemme15/issues/52)).

1. Unplug the cable, move the switch to the other position, plug it back in and run the quick test again.
2. If the engine answers there, the cable connects only one of the two pins at a time. Use that position for the engine and the first one for the rest of the car.
3. If the engine is silent in both positions, save the traffic log (Log page) and [open an issue](https://github.com/Expos-AI/Klemme15/issues/new/choose).

## Only the engine and gearbox answer

On K-line cars like the E46, the engine (DME) and gearbox (EGS) use OBD pin 7 and the rest of the car uses pin 8. If those two answer and nothing else does, the cable isn't connecting pins 7 and 8, and Klemme15 says so after the quick test.

1. Put the cable's switch in the K-line position. Unplug the cable, move the switch, plug it back in and run the quick test again.
2. If that changes nothing and your car has a round 20-pin plug under the bonnet, try that plug with a 20-pin adapter. On some early cars it's the only way to reach every module.
3. Still only the two: save the traffic log (Log page) and [open an issue](https://github.com/Expos-AI/Klemme15/issues/new/choose) with your car's build date.

On a Mac, K-line cars read the engine over generic OBD-II at 10,400 baud, a speed macOS only allows through its own serial call. Klemme15 uses that call, and it's confirmed working on a Mac with an FTDI cable (#40). If your Mac still refuses the speed, the app says so, and the traffic log helps us fix it. The engine computer also has to be woken with a 25 ms pulse. Up to 0.99.75 that pulse came out far too long on Macs and Linux computers, so an engine computer could stay silent there that answers on Windows. Klemme15 now times it itself; that still needs confirming on a car. Some early E46 engine computers (the MS42) don't answer OBD-II at all; Klemme15 then reads their faults, and the MS42's live values, over BMW's DS2 protocol at 9,600 baud instead. EDIABAS mode (your own BMW files) on a Mac now sets 10,400 baud the same way; that still needs confirming with a cable on a Mac.

## ELM327 adapters

A Bluetooth or USB ELM327 OBD adapter works on D-CAN cars (the E90 family, and the E60 and E87 families from March 2007), with or without BMW files. It can't talk to K-line cars like the E46, so those still need a K+DCAN cable.

1. Pair a Bluetooth adapter first. Windows gives it two COM ports, one incoming and one outgoing; use the outgoing one. If the ports don't appear after pairing from Settings, pair it again with the Bluetooth device pairing wizard (search for "Add a device" in the Start menu). The port numbers can change when you pair other devices.
2. In the Garage, press **Connect to my car**, tick **It's an ELM327 adapter**, and pick the adapter's port. With BMW files, also tick **Use my own BMW files (EDIABAS mode)** as usual.
3. Connect. The first answer can take a couple of seconds while the adapter sets itself up.

An adapter is slower than a cable. It waits about a second for each module that isn't fitted and can't ask every module at once, so the quick test takes noticeably longer, and live data updates less often. Cheap clones vary a lot; if one won't set itself up, a different adapter often will. Klemme15 uses EdiabasLib's ELM327 code for this, which comes with every release, but no BMW file is involved. ELM327 support is new (0.99.50 in EDIABAS mode, 0.99.52 without BMW files) and hasn't been tried on a car yet, so please [report](https://github.com/Expos-AI/Klemme15/issues/new?template=beta-report.yml) how it goes, with the adapter's name.

## When the car goes quiet

If the car stops answering during live data, Klemme15 says so after about four seconds instead of looking frozen: a loose plug, the ignition switched off, or a cable that's failing. Check both ends of the cable and the ignition. If it keeps happening on a car that's otherwise fine, try another cable: a failing cable can look like a frozen program in any diagnostic tool.

## Wi-Fi cables

A cable behind a Wi-Fi bridge (ser2net on a Raspberry Pi, or an ESP32) works too: type `rfc2217://address:port` or `tcp://address:port` in the Garage instead of picking a port. It's best on D-CAN cars; K-line timing over Wi-Fi is less dependable. K-line cars need `rfc2217://`, because the bridge has to change speed and parity (up to 0.99.75 Klemme15 asked the bridge for the wrong parity, so E46-era modules couldn't answer over Wi-Fi).
