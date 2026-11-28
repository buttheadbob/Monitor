# Lag from the network

Sim speed measures how fast the server runs the world. It does not measure whether players get the results. A server can read sim speed 1.00 while a player rubberbands, because the server cannot send to that player fast enough, or the player's connection cannot take what is sent. That lag is in the network, and the frame lists do not show it.

If players complain and `!monitor status` shows sim speed 1.00 and a healthy frame, look here.

## The quick look

```text
!monitor net
```

This shows the last 10 seconds, and `--secs=N` changes that, up to 3600. On the example server nobody is connected, so everything reads zero:

```text
### Network
`Over ` **10 s**
`Sending ` **0.0 KB/s**
`Receiving` **0.0 KB/s**
`RPCs in ` **0.0 /s**
```

With players on, the reply has more. This is a made-up reply, to show what to look for:

```text
### Network
`Over     ` **60 s**
`Sending  ` **412.5 KB/s**
`Receiving` **38.2 KB/s**
`RPCs in  ` **96.0 /s**
**Players**
> `To them  From them  RPC/s  Ping  Queue` Player
> `   48.2        3.1      9    45    0.0` Player One
> `   40.7        2.8      7    88    0.0` Player Two
> `   36.9        4.0     12   190  212.5` Player Three
*To them and From them are KB/s, Ping is ms, Queue is KB.*
```

### Reading it

- **To them** is what the server sends to that player. **From them** is what the server receives from them.
- **Ping** is the round trip in ms.
- **Queue** is data that is waiting to be sent to that player. This is the number to watch.

A queue near 0 is healthy. A queue that keeps growing means the player cannot receive data fast enough. This often explains rubberbanding while sim speed is 1.00. In the made-up reply, Player Three has a queue of 212.5 KB and a ping of 190 ms, so that player cannot receive fast enough.

Players who connect through Epic Online Services (EOS) do not report queued data, so they always show a queue of 0.

## What is being sent

The full reply also splits what the server sends by kind:

| Kind | What it is |
|---|---|
| State sync | Positions and movement, sent again and again. |
| Events | RPCs, the game's single events. |
| Replication | Things coming into and leaving a player's view. It is large when grids stream in. |
| Other | The rest. |

**Replication** is large when grids stream in.

## The costliest messages

```text
!monitor rpcs
```

An RPC is a message between a player's game and the server. This lists the RPCs that cost the server the most time to handle, then the biggest messages the server sent. On the example server there is no traffic:

```text
**Top RPCs received**
Nothing recorded.
**Top RPCs sent**
Nothing recorded.
```

The `net` reply ends with the biggest events the server sent, written like this (made-up names):

```text
**Biggest events sent**
> `KB/s  Events/f` RPC
> `31.4       0.8` MyCubeGrid.OnGridChangedRPC
> `12.0       2.1` MyInventory.OnInventoryContentChanged
```

A row with a high KB/s is a message that goes out a lot or is large. Start with the biggest row.

## Over time

The **Network** tab in Quasar shows sent and received KB/s over the range, the costliest RPCs over time, and the **Players now** table with queue, ping and **Refused**. **Refused** counts the sends the network layer refused for that player since the server started.

![The Network tab](images/example/tab-Network.png)

*The Network tab.*

Open the tab when a player says "it was bad at 9 pm", set the range to cover that time, and look for a queue or a ping that rose then.
