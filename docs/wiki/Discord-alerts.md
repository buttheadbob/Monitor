# Discord alerts

**In short:** Monitor can write to a Discord channel when a server lags, and again when it recovers. This page helps you set it up and fix it when no post arrives.

You need Quasar for this. You don't need a Discord bot. Monitor uses a **webhook**: a secret web address that lets a program post in one channel.

## On this page

- [Step 1: make a webhook in Discord](#step-1-make-a-webhook-in-discord)
- [Step 2: give it to Monitor](#step-2-give-it-to-monitor)
- [Step 3: test it](#step-3-test-it)
- [Step 4: add a link to each post](#step-4-add-a-link-to-each-post)
- [One server or all servers](#one-server-or-all-servers)
- [What the posts say](#what-the-posts-say)
- [When something goes wrong](#when-something-goes-wrong)
- [Remove a webhook](#remove-a-webhook)
- [Good to know](#good-to-know)

## Step 1: make a webhook in Discord

You need the right to manage webhooks in that Discord server.

1. In Discord, open the settings of the channel that should get the alerts.
2. Open **Integrations**, then **Webhooks**.
3. Create a webhook.
4. Copy its URL.

> **Careful:** Keep the URL secret. Anyone who has it can post in your channel.

## Step 2: give it to Monitor

You need the right to manage Discord in Quasar. See [Permissions](Permissions).

1. Open the Monitor page in Quasar and pick your server.
2. Open the **Incidents** tab.
3. Open **Discord alerts**.
4. Paste the URL in **Webhook URL**.
5. To use it for all servers, turn on **For all servers**. To use it for this server only, leave it off.
6. Click **Save webhook**.

![The Discord alerts panel with no webhook set: the Webhook URL box, the For all servers switch, the buttons, and the box for the Quasar address](images/settings-discord.png)

*The Discord alerts panel on a test server, before a webhook is set.*

You should see **Saved as this server's webhook.** or **Saved as the webhook for all servers without their own.** The URL is never shown again.

## Step 3: test it

1. If you saved the webhook for all servers, turn on **For all servers**. If you saved it for this server, turn it off.
2. Click **Send a test**.
3. Look in the Discord channel.

You should see a post with the title **Monitor can post here**.

## Step 4: add a link to each post

This step is optional. With it, each alert has a link that opens its [incident](Glossary#incident) in Quasar.

1. Copy the address you open Quasar at, for example `https://quasar.example.com/`.
2. Paste it in **Quasar address for links in alerts**.
3. Click **Save address**.

You should see **Saved. Alerts link to their incident at** and the address. The address is used for all servers.

Whoever clicks the link still has to be able to reach Quasar and have access to it. To have no link, empty the box and save.

## One server or all servers

| You want | Do this |
|---|---|
| All servers in one channel | Save one webhook with **For all servers** on |
| Each server in its own channel | Pick each server in turn, and save its webhook with **For all servers** off |
| One channel for most servers, another for one of them | Do both. A server with its own webhook uses only that one |

The panel says which webhook the server you picked uses:

- **This server has its own webhook.**
- **This server uses the webhook for all servers.**
- **No webhook is set for this server.**

## What the posts say

For slow sim speed or slow frames you normally get three posts:

| When | Post |
|---|---|
| Within about 30 seconds | **Lag on SERVER: sim speed 0.62**, with when it started and which limit it passed |
| About 30 to 60 seconds later | **What's behind the lag on SERVER**, with the costliest things Monitor measured |
| One minute after the lag ends | **SERVER recovered**, with how long it lasted, the lowest sim speed and the worst frame |

The second post lists up to three each of grids, mods and plugins, scripts and session components, and the slowest calls. Numbers are time on the [game thread](Glossary#game-thread) in [ms/f](Glossary#msf). Time on worker threads is in brackets.

Times in the text are in UTC. A server in a cluster has the cluster's name in brackets.

<details>
<summary>All the other posts</summary>

| Post | When |
|---|---|
| **Freeze on SERVER** | One frame took very long. You get one post, with the frame time and the slowest calls. It waits up to about a minute for the evidence, and goes without it after that. |
| **Lag on SERVER is still going (35 min): latest measurement** | The lag came back less than a minute after it had stopped, so it is still the same incident. |
| **SERVER restarted during lag** | The server restarted before the lag had ended. |
| **SERVER: lag ended while Quasar was down** | Quasar was not running when the lag ended, so how long it lasted isn't known. |
| **SERVER: lag ended, the node is idle** | A cluster node had nothing left to do, so it stopped sending data. |

A post can also say **Unusual for this server**, with what was higher than it normally is at that hour. When the evidence failed or was lost, a post says so.

If a freeze turns into longer lag, or a restart ends it, before its first post has gone, its start and its end come together in one post.

</details>

What counts as lag, and the wait between two alerts, are in [Settings](Settings#lag-settings).

## When something goes wrong

First look in the **Discord alerts** panel. If the last post failed, it says **Last post failed at**, the time and the reason. It forgets this when a later post works, or when Quasar restarts.

| Message | What to do |
|---|---|
| "the webhook no longer exists" | Create a new webhook in Discord and save it. |
| "Discord refused the post, with status N" | Click **Send a test**. If that fails too, create a new webhook. |
| "Discord is limiting posts, so one alert was dropped" | Nothing. It passes by itself. Many alerts close together cause it. |
| "Monitor can't reach Discord" | Check the internet connection and the firewall of the computer Quasar runs on. |
| "Lag watching is off, so nothing will be posted." | Turn on **Watch for lag** under **What counts as lag**. |

Messages when you save or test:

| Message | What to do |
|---|---|
| "Paste a webhook URL to save, or use Remove…" | The box is empty. Paste the URL first. |
| "That isn't a Discord webhook URL." | Copy the URL from Discord again. It starts with `https://discord.com/api/webhooks/`. |
| "This server has no webhook of its own. …" | Save one for this server, or turn on **For all servers** to test the shared one. |
| "There's no webhook for all servers yet. …" | Paste one, turn on **For all servers**, and save it first. |
| "That isn't a full web address. …" | Start the Quasar address with `https://` or `http://`. |
| "Leave the user name and password out of the address…" | Take them out of the Quasar address. |
| "Leave out anything after a ? or #…" | Use only the first part of the Quasar address. |
| "That's a Discord webhook. It goes in the Webhook URL box…" | You pasted the webhook in the wrong box. |

The test works, but you get no alerts? See [No alert although the server lagged](Troubleshooting#no-alert-although-the-server-lagged).

You get two messages for one lag? Quasar has its own sim speed alerts. Give Monitor a channel of its own.

## Remove a webhook

1. Open **Discord alerts** on the **Incidents** tab.
2. For this server's own webhook, turn **For all servers** off. For the shared one, turn it on.
3. Click **Remove this server's webhook** or **Remove the shared webhook**.

A server without its own webhook uses the shared one, if there is one.

## Good to know

- Mentions are off. A grid with the name `@everyone` can't ping anyone.
- The webhook only sends. You can't run Monitor commands through it.
- Only Discord webhook addresses are accepted. Monitor always posts to `discord.com`.
- To post in a thread of the channel, add `?thread_id=` and the thread's ID to the end of the webhook URL.
- Monitor never shows the webhook on a page and never writes it to a log. It is in `settings.json` in the `monitor` folder in Quasar's data folder. Keep that file private.

---

**Next:** [Lag alerts and incidents](Lag-alerts-and-incidents) · **See also:** [Settings](Settings), [Permissions](Permissions), [Troubleshooting](Troubleshooting#discord-gets-no-posts)
