# Lag from physics

Physics is the part of the frame where the game moves everything that can move and checks what touches what. Monitor splits its time by stage, and then by cluster, so you can tell whether the cost is in the world as a whole or in one place.

## Is it physics?

`!monitor status` shows the frame by part. If **Physics** is the biggest part of the frame, read on. In the example server it is not:

```text
> `ms/f` Part
> `5.69` Session
> `5.67`  Components
> `1.28`   Physics
> `0.08`   Entities before
```

Physics is 1.28 ms here, and Components is 5.67 ms, so physics is not the problem. See [Find lag](Find-lag) for how to follow the big part instead.

## The stages and the clusters

```text
!monitor physics
```

This times every call for 10 seconds, shows the physics stages, then times each cluster on its own. From the example server:

```text
### Physics
`Measured ` **10.0 s**
`Frames ` **601**
`Sim speed ` **1.00**
`Frame avg ` **7.35 ms**
> `ms/f Frame` Stage
> `1.75 23.8%` Physics
> `1.73 23.5%`  Step
> `0.02 0.2%`  Rigid bodies
> `0.00 0.0%`  Cluster space
Timed 3 of 3 active clusters, each alone in turn.
*This added at most 0.83 ms/f. Alone and Peak are ms per physics step, with every physics thread to itself, so they add up to more than normal physics.*
> `Grids Km Alone Share Peak` Cluster
> ` 33 6.4 0.51 33.9% 0.91` [0] rotor-parent-2, pb-single
> ` 1 0.0 0.51 33.6% 0.96` [1] gear-sub-bare
> ` 5 0.1 0.49 32.5% 0.68` [2] planet-rotor-parent, planet-large
```

**Stage** tells you which part of physics is the cost. Here almost all of physics is the **Step**, which is the physics engine moving the world forward. If **Rigid bodies** or **Cluster space** were the large one, the cost would be in that stage instead of the step.

**Cluster** is a group of objects close together, which the engine steps as one unit. Each row is a cluster, written with its number and its two costliest grids.

| Column | What it tells you |
|---|---|
| Grids | How many grids are in the cluster. |
| Km | How wide the cluster is. |
| Alone | How long the cluster takes to step by itself. Use it to rank clusters. |
| Share | Its share of all cluster time. |
| Peak | Its slowest step, in ms. |

### Reading the three clusters

In this example the three clusters have almost the same Alone (0.49 to 0.51 ms) and a Share near a third each, so no cluster stands out. Cluster 0 holds 33 grids and is 6.4 km wide, and it costs the same as cluster 1, which has one grid.

On a server where physics lags, you expect one row to stand out. For example, the made-up reply under physics on the [Commands](Commands#monitor-physics) page has one cluster at 48% of cluster time. That is the one to look into.

## Find what is in a cluster

After `physics` or `diagnose`, you can look into a cluster by its number:

```text
!monitor physics --inspect=0
```

This lists the grids in cluster 0, at most 30. To see them in the world:

```text
!monitor physics --takeme=0
```

This moves your character to a free spot by the biggest grid in the cluster and sends GPS markers for its grids. You must be out of a seat and alive. When you have seen enough:

```text
!monitor physics --takeme=done
```

That takes you back where you were and removes the markers. See [Commands](Commands#monitor-physics) for every reply.

## Look inside the physics step

If the **Step** is the big stage, you can see what the game does inside it. Start with the physics method and follow the biggest call down. Each answer lists what the method called, biggest first. From the example server:

```text
!monitor drill MyPhysics.Simulate
> ` 1 1.64 0.00 2.10 M` [0] MyPhysics.SimulateInternal (Game)
> ` 1 0.00 0.00 0.13 M` [1] MyPhysics.UpdateMemoryStats (Game)

!monitor drill 0
> ` 1 1.60 0.00 2.16 M` [0] MyPhysics.StepWorlds (Game)
> ` 1 0.01 0.00 0.07 M` [1] MyPhysics.UpdateActiveRigidBodies (Game)

!monitor drill 0
> ` 1 1.60 0.00 2.22 M` [0] MyPhysics.StepWorldsInternal (Game)

!monitor drill 0
> ` 1 1.58 0.00 1.96 M` [0] MyPhysics.StepWorldsParallel (Game)
```

Each step down shows the same 1.6 ms, so the cost is all in the physics engine's own step and nothing around it. `!monitor drill 0` looks inside row 0 of the last answer. See [Look inside a method](Lag-look-inside).

## Over time

The **Tree** tab shows where the frame time goes over a range, as a tree. Open **Physics** to see its stages over time. If physics grew at some point in the range, that is where you see it.
