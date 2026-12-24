# Lag from physics

**In short:** see whether physics is what slows the server, and find the place in the world that costs the most.

Physics is the part of the game that moves things and checks what touches what. The game groups objects that are close together into a **cluster**, and moves each cluster as one piece of work. So the question is: which cluster is slow, and what is in it?

> **Careful:** A physics cluster is a group of grids that are near each other. It has nothing to do with a cluster of servers in Quasar.

## On this page

- [Is it this kind of lag?](#is-it-this-kind-of-lag)
- [See which part of physics it is](#see-which-part-of-physics-it-is)
- [Find the slow cluster](#find-the-slow-cluster)
- [What the numbers mean](#what-the-numbers-mean)
- [Go and look](#go-and-look)
- [What to do about it](#what-to-do-about-it)

## Is it this kind of lag?

It probably is when you see one or more of these:

- On the **Overview** tab, the **Physics** band is the biggest, or it grew when sim speed fell.
- The lag comes with a crash, a fight, or many loose objects in one place.
- `!monitor status` shows a large **Physics** row.

## See which part of physics it is

1. Open the **Tree** tab.
2. Find **Physics**. Read **Total ms/f** and **Share of frame** in its row.
3. Look at the rows inside it.

![The Tree tab on a test server. Physics takes 2.15 ms per frame, 24.9% of the frame. Nearly all of that is in the row Step, which is 2.11 ms.](images/tree.png)

*The Tree tab on a test server. **Physics** takes 2.15 ms of an 8.66 ms frame, and 2.11 ms of that is **Step**.*

| Row | What it is |
|---|---|
| **Step** | The physics engine moves the world forward. The game thread waits for the physics threads here. |
| **Rigid bodies** | The game's own work on the objects that move |
| **Characters** | The game's own work on characters |
| **Cluster space** | Work on the clusters themselves |
| **Raycasts** | Checks along a line through the world |

A row that took no time may be missing. If **Step** is the biggest, go on and find the slow cluster.

## Find the slow cluster

**On the page:**

1. Open the **Runs** tab.
2. Make sure **Also time physics clusters** is on.
3. Click **Start run**. After 10 seconds, the result opens.
4. Look at **Physics clusters**. Each row says how many grids the cluster has, how wide it is, and names some of its grids.
5. Click the small triangle before a row to see more of its grids.

![The result of a run. The list Physics clusters has two rows: one with 34 grids and 2.96 ms alone, and one with 5 grids and 2.37 ms alone.](images/runs-result.png)

*A run on a test server. Two clusters: 34 grids over 1.5 km take 2.96 ms alone, and 5 grids over 0.1 km take 2.37 ms alone.*

**In chat:**

```text
!monitor physics
```

You get the physics parts, then the clusters. Each cluster has a number in brackets, such as `[0]`.

> **Careful:** Timing clusters changes how the game shares out physics work while the run is going. That is why it can be switched off. `!monitor physics` says how much it added at most.

## What the numbers mean

| On the page | In chat | Meaning |
|---|---|---|
| **ms alone** | `Alone` | How long the cluster takes when it runs alone, with all physics threads for itself |
| **Peak ms** | `Peak` | Its slowest step |
| in the name | `Grids` and `Km` | How many grids it has, and how wide it is |
| (not shown) | `Share` | Its share of the time of all clusters |

Use **ms alone** to put clusters in order. The numbers add up to more than normal physics, because normally clusters run at the same time.

- **One cluster is far above the others:** the problem is in that place.
- **All clusters are about the same:** no single place is the problem. The world has a lot of moving things in general.
- **A cluster with few grids is still slow:** look at what those grids do. In the picture, 5 grids cost almost as much as 34.

## Go and look

After `!monitor physics` or `!monitor diagnose`, an admin can use the cluster's number:

| Type | What happens |
|---|---|
| `!monitor physics --inspect=0` | Lists the grids in cluster 0, up to 30 |
| `!monitor physics --takeme=0` | Moves your character near cluster 0 and sends you GPS markers for its grids |
| `!monitor physics --takeme=done` | Brings you back and removes the markers |

You must be in the game, alive, and out of your seat to use `--takeme`.

> **Careful:** Type `--takeme=done` before you run `physics` or `diagnose` again. A new run forgets the place to bring you back to.

## What to do about it

1. **Go to the place** and look for grids that touch, shake or push against each other.
2. **Look at rotors, pistons, wheels and landing gear.** Try one at a time: lock it or turn it off, and measure again.
3. **Clean up wrecks and loose objects** in that place.
4. **Move busy grids apart,** so they are no longer in one cluster.
5. **Measure again** and compare. On the **Runs** tab, open the new run and click **Compare** next to the old one.

<details><summary>Look deeper into the physics step</summary>

You can follow the time down into the game's own code:

```text
!monitor drill MyPhysics.Simulate
!monitor drill 0
```

`!monitor drill 0` looks inside row 0 of the last answer, so you can repeat it. On a server where the time is really in the physics engine, each answer shows about the same time in its top row, down to `MyPhysics.StepWorldsParallel`. Then nothing around the engine is slow, and the cause is in the world. See [Look inside a method](Lag-look-inside).

</details>

---

**Next:** [Lag from a grid or a player](Lag-slow-grid) · **See also:** [Find lag](Find-lag), [Commands](Commands), [Glossary](Glossary)
