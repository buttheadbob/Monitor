# Check your own grids

This page is for players. If your server feels slow, you can find out whether your own grids are part of it, and which one. You do not need admin rights, and you only ever see your own grids. Other players' grids are never named.

You type these in the game chat.

## What do my grids cost? `!monitor mine`

```text
!monitor mine
```

This lists your 10 costliest grids, from the latest background total. It costs the server nothing, because the numbers are already there. The reply, in the game chat:

```text
Your grids
Estimates from a background total taken 23 s ago. !monitor test measures one properly.
Main and Work are ms/f. Frame is Main as a share of a frame. Rank 3/40 means 2 grids cost more.
pb-single
Main 0.00 Frame 0% Work 0.00 Rank 2/39
pb-light
Main 0.00 Frame 0% Work 0.00 Rank 3/39
pb-caller
Main 0.00 Frame 0% Work 0.00 Rank 7/39
All your grids, game thread 0.01 ms/f
All your grids, share of frame 0.1%
All your grids, work 0.01 ms/f
```

Read it like this:

- **Main** is what the grid costs in every frame, in milliseconds, on the game thread. A frame has about 16.7 ms.
- **Frame** is Main as a share of a frame.
- **Work** is time on other threads. It does not slow the frame by itself.
- **Rank** shows where the grid stands among all grids on the server. `2/39` means 1 grid costs more and 38 cost less. Rank 1 is the costliest grid on the server.
- The last three lines are the total for all your grids.

If your grids rank near the top and their Main is large, they are part of the problem. If their Main is near 0, as it is here, they are not.

If you have more than 10 grids, the reply ends with "And N more."

### Things you may be told

| Reply | Meaning |
|---|---|
| "You can ask again in 4 s." | You can ask once every 5 seconds. |
| "None of your grids were in the latest total. A grid that does nothing costs nothing." | The grids you own cost too little to be in the total. |
| "There's no total to read right now. They arrive every 30 seconds, so try again shortly." | The server has not made a total yet. |
| "Admins have paused background totals, so there's nothing to read right now." | An admin turned detail off. |
| "Monitor is busy measuring. Try again in N s." | A measurement is running. |

## Measure one grid properly: `!monitor test`

`mine` gives estimates. `test` times every call of one grid for 5 seconds, and shows what is inside it.

Sit at the controls of your grid and type:

```text
!monitor test
```

Or name the grid, exactly as it is named in the game:

```text
!monitor test pb-light
```

```text
Measuring 'pb-light' for 5 s. Results follow when it's done.
```

Five seconds later, the result arrives:

```text
Test of 'pb-light'
Measured 5.0 s, Sim speed 1.00
This grid
Main 0.00 Frame 0% Work 0.00 Peak 0.01
-- Block types --
MyBatteryBlock
Main 0.00 Frame 0% Work 0.00 Peak 0.01
-- Blocks --
LargeBlockBatteryBlock
Main 0.00 Frame 0% Work 0.00 Peak 0.01
-- Scripts --
'pb-light' in 'pb-light'
Main 0.00 Frame 0% Work 0.00 Peak 0.00
'pb-answers' in 'pb-light'
Main 0.00 Frame 0% Work 0.00 Peak 0.00
Main and Work are ms/f, Peak is ms.
```

The result has three lists:

- **Block types** shows which kinds of block in your grid cost the most. Many refineries or rotors add up.
- **Blocks** shows the same by the exact block.
- **Scripts** shows each programmable block in the grid, with its own cost. A script that costs a lot is the first thing to fix. **Peak** is the slowest single run, so a script with a small Main and a large Peak causes stutters. See [Lag from a slow script](Lag-slow-script).

### The limits

A test costs the whole server, so it has limits that an admin can change:

| Limit | Default |
|---|---|
| A test runs for | 5 seconds |
| One player can test once every | 10 minutes |
| Any test on the server, after the last ends | 1 minute |
| Lowest sim speed to allow a test | 0.80 |
| Which grids | Only grids you own |

If you are held back, the reply says why and how long to wait, for example "You can test again in 7 min 18 s."

If the grid you named does not exist, you get:

```text
No grid of yours has exactly that name. !monitor mine lists your grids.
Names are searched at most every 5 s.
```

If you type `!monitor test` without sitting at a seat, you get:

```text
Sit at the controls of your grid, or name it: !monitor test My Ship
```

## Other commands

Players can use `!monitor howto` for a short help text. Admin commands, such as `status` and `diagnose`, answer "You do not have permission to use that command." for a player.

If the numbers say your grid is fine and the server still lags, the cause is somewhere else, and your admin can use [Find lag](Find-lag) to look.

To change or turn off these commands, an admin uses [Settings](Settings#player-settings). See also [Commands](Commands#player-commands).
