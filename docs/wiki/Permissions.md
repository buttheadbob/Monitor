# Permissions

**In short:** this page shows who can see and do what with Monitor, in Quasar and in the game chat. Use it to give people the right access, or to keep the figures from someone.

## On this page

- [In Quasar: the three roles](#in-quasar-the-three-roles)
- [What each right allows](#what-each-right-allows)
- [Give someone access](#give-someone-access)
- [Keeping Monitor's figures from someone](#keeping-monitors-figures-from-someone)
- [In the game chat](#in-the-game-chat)
- [What players can see](#what-players-can-see)

## In Quasar: the three roles

Quasar gives each account a **role**. A role is a set of rights. These are Quasar's own roles, and Monitor uses them.

| With this role, you can | viewer | editor | admin |
|---|---|---|---|
| Look at Monitor's charts, lists, incidents and saved runs | Yes | Yes | Yes |
| Start runs and look inside methods | No | Yes | Yes |
| See and change Monitor's settings | No | Yes | Yes |
| See and change the Discord alerts | No | Yes | Yes |
| Install Monitor in Quasar, on the **UI Plugins** page | No | No | Yes |

An account with no role can't open the Monitor page.

This is how it is when nobody has changed Quasar's rules. An admin can change what a role may do.

## What each right allows

Behind the roles are four rights that Monitor asks for. You see these names in Quasar.

| Right | What it allows in Monitor |
|---|---|
| **CanView** | Open the Monitor page. Read all charts and lists, incidents, saved runs, comparisons, the **Patches** tab, the all servers view and Full charts. |
| **CanControlServers** | Start and delete runs. Use **Profile** on Quasar's **Entities** page. Measure what patches cost. Do anything on the **Inside** tab, searching too. |
| **CanEditConfigs** | See and change the settings: what counts as lag, player commands, history length, Debug logs and **Advanced**. |
| **CanManageDiscord** | See the Discord alerts panel. Save, remove and test webhooks. Change the Quasar address used for links in alerts. |

Without a right, this is what you see:

| Missing right | What you see |
|---|---|
| CanControlServers | The **Runs** tab says "Starting a run needs permission to control servers." The **Inside** tab says "This needs permission to control servers." These are also missing: the audit on **Patches**, **Look inside** on **Mods** and **Network**, **Delete** on **Runs**, and **Profile** on the **Entities** page. |
| CanEditConfigs | The settings parts are not on the **Incidents** tab. |
| CanManageDiscord | **Discord alerts** is not on the **Incidents** tab. |

![The Incidents tab with five closed parts: What counts as lag, What players can run, History and logs, Advanced, and Discord alerts, and the list of incidents below](images/incidents.png)

*The Incidents tab on a test server, for someone with all rights. A viewer sees only the list of incidents.*

Quasar checks the rights again on every request, so a hidden button can't be reached another way. An AI assistant connected to Quasar can't change anything in Monitor, and can't search on the **Inside** tab.

## Give someone access

Only a Quasar admin can do this.

1. In Quasar, open **Security**.
2. Give the person's account a role: **viewer** to look, **editor** to measure and change settings too.
3. Ask the person to open the Monitor page.

> **Tip:** Give **viewer** to people who only need to see what is slow. A run costs the server some time while it goes, and only people who can control servers can start one.

## Keeping Monitor's figures from someone

To keep the figures from someone, that person must not have **CanView**. Do one of these:

- Give the person no role.
- Take **CanView** from their role: open **UI Plugins**, then **Plugin endpoint authorization**, then **Shared policy role grants**.

> **Careful:** CanView also opens Quasar's own pages. Whoever loses it loses those too.

<details>
<summary>Why turning off single operations is not enough</summary>

Under **Plugin endpoint authorization**, Quasar can also turn off single operations of a plugin, or ask for more rights for them. Those rules don't cover the addresses that Monitor's charts and Full charts read from: `/api/monitor/charts`, `/api/monitor/board` and `/monitor/board`.

These three ask only for **CanView**. So someone with CanView can still read the figures there, even when you turn off Monitor's operations.

</details>

## In the game chat

| Who | Commands |
|---|---|
| Every player | `!monitor howto`, `!monitor mine`, `!monitor test` |
| Admins | All commands |

"Admin" is the promote level **Admin** or higher in the game. Someone else who tries an admin command gets "You do not have permission to use that command."

You can also send commands from Quasar's **Chat** page. That needs **CanControlServers**.

When Monitor notices lag, only online admins get its chat message.

An admin can turn `mine` and `test` off, or limit `test`. See [Settings](Settings#player-settings).

## What players can see

- `!monitor mine` and `!monitor test` show only grids that the player owns most of.
- A rank such as "12/340" says how many grids cost more. It never says whose they are.
- Players can't see the Monitor page, unless you give them a role in Quasar.

![The reply to !monitor mine: a list of grids with what each one costs and its rank](images/player-mine.png)

*A reply to `!monitor mine` on a test server, where a test plugin types the command as a player.*

---

**Next:** [Settings](Settings) · **See also:** [Discord alerts](Discord-alerts), [Commands](Commands), [Check your own grids](Lag-your-own-grids)
