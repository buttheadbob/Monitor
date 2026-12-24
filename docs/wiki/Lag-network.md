# Lag from the network

**In short:** when sim speed is 1.00 but players still jump back or see things late, find out which player can't keep up and what the server sends.

Sim speed says how fast the server runs the world. It doesn't say whether the results reach the players. The server sends each player what happens around them. If a connection can't take it all, the rest waits in a line, and that player sees the world late.

## On this page

- [Is it this kind of lag?](#is-it-this-kind-of-lag)
- [Find the player](#find-the-player)
- [What the numbers mean](#what-the-numbers-mean)
- [Find what is being sent](#find-what-is-being-sent)
- [What to do about it](#what-to-do-about-it)

## Is it this kind of lag?

It probably is when you see one or more of these:

- Sim speed is 1.00 on the **Overview** tab, but players say they jump back ("rubberbanding").
- Only some players have the problem.
- It is worst when many grids come into view.

If sim speed is clearly under 1.00, start with [Find lag](Find-lag). That lag is on the server.

## Find the player

**On the page:**

1. Open the **Network** tab.
2. Go to the table **Players now**.
3. Click the heading **Queued KB** to put the biggest first.
4. Watch it for a minute. New numbers come about every 30 seconds.
5. Look at **Ping ms** in the same row.

![The Network tab with made-up data. Tiles show sending 253 KB/s and receiving 16 KB/s. In the table Players now, Player 105 has 87.9 KB queued and the others have 0.](images/network.png)

*The Network tab, with made-up data. **Player 105** has 87.9 KB waiting. The other players have nothing waiting.*

To see how the queue moved over time, click **Full charts** at the top of the page and find the chart **Waiting to send to each player**. The chart **Ping by player** is there too.

**In chat:**

```text
!monitor net
```

This shows the last 10 seconds. For a longer time, add `--secs=60`. The most is 3600, which is one hour. With players online, the reply has a list of players. This one is made up:

```text
**Players**
> `To them  From them  RPC/s  Ping  Queue` Player
> `   48.2        3.1      9    45    0.0` Player One
> `   36.9        4.0     12   190  212.5` Player Three
```

## What the numbers mean

| On the page | In chat | Meaning |
|---|---|---|
| **Queued KB** | `Queue` | Data that waits to be sent to this player. **This is the number to watch.** |
| **Ping ms** | `Ping` | How long a message takes to the player and back |
| **Down KB/s** | `To them` | What the server sends to this player |
| **Up KB/s** | `From them` | What this player sends to the server |
| **RPCs/s** | `RPC/s` | Messages from this player each second. An RPC is a message that asks the other side to do something. |
| **Refused** | (not shown per player) | Packets for this player that the network refused since the last count, about 30 seconds |

- **A queue near 0** is healthy.
- **A queue that keeps growing** means this player can't take the data as fast as the server sends it.
- **One player has a queue, the others don't:** the problem is most likely that player's connection.
- **Many players have a queue:** look at what the server sends, and at the server's own connection.

> **Careful:** Players who connect through EOS (Epic Online Services) always show a queue of 0, because EOS doesn't report it. For them, look at ping.

## Find what is being sent

1. On the **Network** tab, look at the chart **What's being sent**.
2. Find the biggest band:

| Band | What it is |
|---|---|
| **State sync** | Positions and movement, sent again and again |
| **Events** | Single messages (RPCs), such as a change to a block or an inventory |
| **Replication** | Things that come into a player's view or leave it. It is large when many grids come into view. |
| **Other** | The rest |

3. Is **Events** big? Look at the table **RPCs sent**. The biggest **KB/s** is at the top.
4. The table **RPCs from clients** is about something else: how much server time the players' messages take. A large **Main ms/f** there slows the server itself.

**In chat:** `!monitor net` also shows this split and the biggest events. `!monitor rpcs` makes a 10-second run and lists the costliest messages from players and the biggest ones sent.

## What to do about it

1. **One player:** ask them to check their connection. A cable in place of Wi-Fi, or no downloads at the same time, are quick tests.
2. **Many players:** check the server's own upload speed, and whether something else on the machine uses it.
3. **State sync or Replication is big:** the players see a lot at once. Fewer moving grids in one place helps, and so does a shorter view distance or sync distance in the world settings.
4. **Events is big:** the top row in **RPCs sent** has the name of the message. Look for a mod, a script or a block that changes something all the time.
5. **An RPC costs a lot of server time:** click **Look inside** in its row to see why. See [Look inside a method](Lag-look-inside).

---

**Next:** [Lag from memory and garbage collection](Lag-memory-and-gc) · **See also:** [Find lag](Find-lag), [The full charts](Lag-full-charts), [Join hitch](Join-hitch)
