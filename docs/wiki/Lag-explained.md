# What lag is

**In short:** this page explains, in plain words, what a server does when it lags, and the five numbers that tell you about it. Read it once and the other pages get easier.

## On this page

- [How the server works](#how-the-server-works)
- [What happens when a frame is too slow](#what-happens-when-a-frame-is-too-slow)
- [The five numbers](#the-five-numbers)
- [Three kinds of "lag"](#three-kinds-of-lag)
- [See it on the page](#see-it-on-the-page)

## How the server works

The server builds the world in small steps. One step is a **frame**. In each frame it moves every ship, runs every script, updates every block and sends the news to every player. Then it starts the next frame.

The game wants 60 frames every second. That leaves about **16.7 ms** for each one. (**ms** is a millisecond. A second has 1000 of them.) This is the **frame budget**.

Think of a kitchen that has to send out a plate every 16.7 ms. If the cook is done early, the cook waits a moment. If one plate takes longer, all the plates after it are late.

Most of the work is done by one cook. That is the **game thread**, and Monitor calls it **Main**. Helpers, called **workers**, do some jobs beside it. A busy helper is usually fine. A busy cook is lag.

## What happens when a frame is too slow

When frames take longer than 16.7 ms, the server can't do 60 of them each second. It doesn't skip any. The whole world gets slower instead: ships, tools, refineries and doors all move in slow motion.

**Sim speed** is the number for this. 1.00 is full speed. At 0.50, everything takes twice as long.

So looking for lag means one thing: **find what uses the most time in the frame.**

## The five numbers

You can start with only these five. The first four are on the **Overview** tab. The fifth is in the lists.

| Number | What it tells you | Good | Bad |
|---|---|---|---|
| **Sim speed** | How fast the world runs | 1.00 | Under 0.90, for more than a few seconds |
| **Available** | Free time left in an average frame | Several ms | Near 0 ms: there is no room for more |
| **Frame p99** | 99 of 100 frames were faster than this | Under 16.7 ms | Far over it: players feel short stutters |
| **Server ping** | How long a message takes between the server and its players | Low and steady | High, or jumping up and down |
| **Main ms/f** | How much of each frame one grid, script or mod uses | A small part of 16.7 | A big part of 16.7 |

**An example.** A list shows a script with **Main ms/f** 4.00. It uses 4 of the 16.7 ms in every frame. That is almost a quarter of all the time the server has, for one script.

> **Tip:** The page draws the sim speed gauge green from 0.90, amber from 0.60, and red below that.

## Three kinds of "lag"

Players say "lag" for three different problems. Each one has its own cause.

| What players see | Sim speed | What it is | Read |
|---|---|---|---|
| Everything moves in slow motion | Under 1.00 | The server has too much work in each frame | [Find lag](Find-lag) |
| The game stops for a moment, then goes on | 1.00 before and after | One very long frame | [Lag that comes and goes](Lag-comes-and-goes), [Memory and garbage collection](Lag-memory-and-gc), [Join hitch](Join-hitch) |
| Players jump back, doors react late, shots miss | 1.00 | The connection between the server and the player | [Lag from the network](Lag-network) |

A low frame rate on a player's own screen is something else. That is the player's own computer, and Monitor can't see it.

## See it on the page

![The Overview tab during lag. The gauge shows 0.75 and Available shows 0.0 ms. In the chart, the dark blue-green Plugins band jumps over the red dashed line, and the sim speed line falls.](images/overview-lag.png)

*A test server that lags. All parts of this page are explained above.*

Read it from top to bottom:

1. The gauge says 0.75. The world runs at three quarters of its speed.
2. **Available** says 0.0 ms. No free time is left in the frame.
3. In the big chart, each colour is one part of the work. The red dashed line is the frame budget.
4. The names are under the chart. The dark blue-green band, **Plugins**, grew and pushed the total over the red line. At that moment the sim speed line fell.

So on this server, a plugin is the cause. [Find lag](Find-lag) goes on from here, to the name of the plugin.

---

**Next:** [Install](Install) or [Quick start](Quick-start) · **See also:** [Find lag](Find-lag), [Glossary](Glossary)
