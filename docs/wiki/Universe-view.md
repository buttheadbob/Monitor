# Universe view

**In short:** Quasar can run one world on several servers at once. The Universe view shows such a world on one page: its totals, its servers, and where the time goes across them.

![The Universe view: tiles with totals, three gauges for Node 1 to Node 3, a table of the nodes, and charts](images/universe.png)

*A preview universe with three nodes and made-up data.*

## On this page

- [Three words first](#three-words-first)
- [Open it](#open-it)
- [The totals](#the-totals)
- [The nodes](#the-nodes)
- [The charts](#the-charts)
- [Across the nodes](#across-the-nodes)
- [Runs](#runs)
- [History](#history)
- [When the cluster changes](#when-the-cluster-changes)

## Three words first

- A **cluster** is a group of servers that run one world together.
- A **node** is one of those servers. Each node runs one or more parts of the world.
- A **copy** is a grid that a node shows but doesn't run. A node holds copies of its neighbours' grids, so that things near an edge look right.

If you don't run a cluster, you don't need this page, and Quasar doesn't show the view. To install Monitor on a cluster, see [On a Quasar cluster](Install#on-a-quasar-cluster).

## Open it

1. Open the **Monitor** page in Quasar.
2. Click the **Server** list at the top.
3. Under **Universes**, pick your cluster. It is listed when at least one of its nodes is connected.

The nodes are in the list too. Click a node's name anywhere in the view to open that node's own pages.

**Full charts** opens the charts of every connected server, not only the nodes of this cluster.

## The totals

The tiles at the top are for the whole world: **Players online**, **Grids**, **Blocks** and **PCU**. **Lowest sim speed** shows the slowest node, with its name.

Copies aren't counted, so a grid counts once. While a grid moves from one node to another, it can count twice or not at all, for up to 30 seconds.

The totals cover only nodes that are connected.

### When you see a dash

A dash means Monitor can't give a true total. A notice, "No totals yet", names the nodes it waits for. The reasons are:

| Reason | What to do |
|---|---|
| The node has just started | Wait up to 30 seconds. |
| The node is paused | Its count comes back when it runs again. |
| The node isn't answering, or its count has stopped | Open the node's own page, and check its log. |
| The node has an older Monitor that can't say which grids are its own | Update Monitor on that node. |

Only **Players online** shows a dash when a node can't tell which players are its own.

## The nodes

Each node has a gauge, as in the [All servers view](All-servers-view#the-gauges). The table has one row for each node. Two columns are only in this view:

| Column | What it means |
|---|---|
| **Part** | What the node runs now. See the next table. |
| **Copies** | How many grids it holds as copies of other nodes' grids. They aren't in its **Grids**, **Blocks** or **PCU**. |

| **Part** says | What it means |
|---|---|
| **Running 2 parts** | The node runs that many parts of the world. |
| **Running** | It runs, and the cluster didn't say how many parts. |
| **Idle** | It runs no part now. It is a spare, or nobody is near its part of the world. |
| **World Authority** | It keeps what the nodes share, and runs no grids. |
| **Count stopped** | Monitor on it can't count the world any more. Its log says why. |
| **Not known yet** | The node hasn't said. |

> **Tip:** An idle node steps only a few times a second, on purpose. That isn't lag. Monitor shows no sim speed for it, leaves a gap in its charts, and sends no alerts about it. If it was lagging when it became idle, that incident closes.

## The charts

These are the same 12 charts as in the [All servers view](All-servers-view#the-charts), with one line for each node of this cluster.

## Across the nodes

Three tables look at the world as a whole:

- **Costliest grids** lists the 25 grids that cost the most, with the node that runs each one. The numbers come from each node's latest [background total](Glossary#background-total). A grid that has just moved can be listed for both nodes for up to 30 seconds.
- **Who is where** lists each player online, with their faction, node, ping and the data sent to them.
- **Latest lag** lists the 10 latest incidents. Click **Open** to see one on its node.

## Runs

A [run](Glossary#run) measures one node. To measure the whole world, start a run on the **Runs** tab of each node.

## History

Each node keeps its own history. Quasar gives a node a fixed place in its cluster, and Monitor keeps the history by that place. So when a node is replaced, the charts carry on.

## When the cluster changes

An update of Quasar's cluster can change something that Monitor uses. Then only the part that used it stops, and everything else carries on.

<details>
<summary>What you lose, and when</summary>

| What changed | What you lose |
|---|---|
| The cluster can't say which grids are a node's own | The totals, and telling an idle node from a slow one. Each node still counts, but its counts can hold copies. |
| The cluster can't say which players are on which node | The total of players, and each node's number of players in this view. |
| The cluster can't say how many parts a node runs | The number under **Part**, and telling an idle node from a slow one. |
| The cluster's plugin replaces game code in a way Monitor doesn't know | The costs measured in that code. The **Patches** tab of the node lists them. |

Monitor writes each of these to the node's log once.

The cluster's plugin puts its own code around every grid's update. Monitor knows this, times what is inside, and leaves the cluster's code in place.

</details>

---

**Next:** [Reading the pages](Reading-the-pages) · **See also:** [All servers view](All-servers-view), [Install](Install#on-a-quasar-cluster), [Troubleshooting](Troubleshooting)
