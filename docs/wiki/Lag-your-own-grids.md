# Check your own grids

**In short:** this page is for players. Two chat commands tell you whether your own ships and stations slow the server, and which one does.

You don't have to be an admin. You only see your own grids. A **grid** is any ship or station. The names of other players' grids are never shown.

You type both commands in the game's chat.

## Step 1: see all your grids

```text
!monitor mine
```

You see your 10 costliest grids, the costliest first, and a total. It costs the server nothing.

![A reply to monitor mine in a chat window. It lists pb-light, pb-single and pb-caller with Main, Frame, Work and Rank, and then the totals for all grids.](images/player-mine.png)

*A reply on a test server, seen on Quasar's Chat page. The picture shows a test tool that types for a player. You type only `!monitor mine`.*

What it says:

| Word | Meaning |
|---|---|
| **Main** | The time the grid takes in every step of the game, in ms (thousandths of a second). **This is the number that matters.** |
| **Frame** | The same time, as a share of one step |
| **Work** | Time on helper threads. It doesn't slow the game by itself. |
| **Rank** | Where the grid stands on the server. `3/39` means that 2 of the 39 grids cost more. |
| **All your grids** | The totals for everything you own |

**Is it a problem?** The server has 16.7 ms for one step, for everything and everyone.

- **Main is 0.00 or 0.01:** your grid is fine.
- **Main is 1 ms or more:** your grid takes a real part of the server's time. Go on with step 2.
- **Rank 1 with a small Main** is not a problem. Some grid always has to be first.

These numbers are estimates.

## Step 2: test one grid

1. Sit down at the controls of your grid, and type:

```text
!monitor test
```

Or type its name. The name must be complete:

```text
!monitor test My Ship
```

2. You see that the test has started. It takes 5 seconds.

![A chat window with several tries of monitor test. The last one says: Measuring pb-light for 5 s. Results follow when it's done.](images/player-test-started.png)

*Different replies on a test server. At the bottom, the test of `pb-light` has started.*

3. Wait for the result.

![The result of the test of pb-light. It has a line for the grid, and lists for block types, blocks and scripts, all close to 0.00.](images/player-test-result.png)

*The result on a test server. This grid costs almost nothing.*

The result has four parts:

| Part | What it tells you |
|---|---|
| **This grid** | The cost of the whole grid |
| **Block types** | Which kinds of block cost the most. The names are the game's code names, such as `MyBatteryBlock`. |
| **Blocks** | The same, by the exact block |
| **Scripts** | Each programmable block on the grid, with its own cost |

**Peak** is the slowest single time. A script with a small **Main** and a big **Peak** makes the game stutter.

## What you can do

1. **A script is at the top:** let it run less often, or turn the programmable block off when you don't need it. See [Lag from a slow script](Lag-slow-script).
2. **A block type is at the top:** you may have many of them. Turn off the ones you don't use.
3. **All numbers are small, but the server still lags:** the cause is not your grid. Tell your admin when it lagged. They can use [Find lag](Find-lag).

## When you get another reply

**From `!monitor mine`:**

| Reply | Meaning |
|---|---|
| "You can ask again in 4 s." | You can ask once every 5 seconds |
| "None of your grids were in the latest total. A grid that does nothing costs nothing." | Your grids cost nothing, or you own none |
| "There's no total to read right now. They arrive every 30 seconds, so try again shortly." | Wait a moment and try again |
| "Monitor is busy measuring. Try again in …" | Somebody is running a measurement |
| "Admins have paused background totals, so there's nothing to read right now." | An admin turned this off |
| "Admins have turned this command off." | Your server doesn't allow it |

**From `!monitor test`:**

| Reply | Meaning |
|---|---|
| "Sit at the controls of your grid, or name it: !monitor test My Ship" | You are not at any controls, and you gave no name |
| "No grid of yours has exactly that name. !monitor mine lists your grids." | Check the name. Capital letters don't matter. |
| "You can only test your own grids." | You sit in a grid that somebody else owns |
| "You can test again in 7 min 18 s." | You can test once every 10 minutes. After a name that wasn't found, you only wait 5 seconds. |
| "Someone else just ran a test. Try again in …" | There is a break of 1 minute between two tests on the server |
| "Another measurement is running or just ran. Try again in …" | Someone else is measuring. Wait that long, then try again |
| "The server is busy, and a test would add to that. Try again when it's settled." | Sim speed is under 0.80 |

A test costs the whole server a little, so it has these limits. The 5 seconds, the 10 minutes and the 0.80 are the normal values. An admin can change them.

`!monitor howto` shows a short help text. The other commands are for admins, and answer "You do not have permission to use that command."

> **For admins:** you can change the limits, or turn the two commands off, under **What players can run** on the **Incidents** tab. See [Settings](Settings).

---

**Next:** [Lag from a slow script](Lag-slow-script) · **See also:** [What lag is](Lag-explained), [Commands](Commands), [Glossary](Glossary)
