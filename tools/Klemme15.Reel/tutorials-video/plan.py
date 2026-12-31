#!/usr/bin/env python3
# Klemme15: open-source BMW diagnostics
# Copyright (C) 2026 Kindric Castro
# SPDX-License-Identifier: GPL-3.0-or-later
"""When everything happens in the tutorials video. 96 beats a minute: a beat is 0.625 s, a bar 2.5 s, and every cut is on a bar."""
FPS = 30
BAR = 2.5
LENGTH = 55.0
HOOK, APP, PAGE, TESTS, JOBS, DEMO, END = 0.0, 5.0, 10.0, 20.0, 30.0, 40.0, 45.0
POINTS = 1.4, 2.3, 3.2                       # when each line about the app appears, after APP

# (lesson, step to start at, seconds after it, speed, label on screen)
TESTS_CLIPS = [("chain", 4, 0.4, 1.8, "Vacuum leaks"), ("vanos-test", 2, 2.6, 2.4, "VANOS"), ("low-boost", 6, 2.2, 1.6, "Low boost"), ("water-pump-health", 2, 1.5, 2.2, "The electric water pump")]
JOBS_CLIPS = [("service-run", 4, -2.6, 3.0, "Register a new battery"), ("steering-angle", 4, -1.5, 2.2, "Calibrate the steering angle"),
              ("windows", 5, -1.5, 2.2, "Get one-touch windows back"), ("transfer-case", 6, -2.5, 2.4, "Relearn the transfer case")]
MISFIRE = "misfire"
