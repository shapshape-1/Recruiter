# Recruiter

A Dalamud plugin for FFXIV that finds New Adventurers and Returners, remembers who you have contacted, and sends them your saved scripts.

## Install

1. In game, type `/xlsettings` and open the **Experimental** tab.
2. Under **Custom Plugin Repositories**, add this address, press **+**, then save:
   `https://github.com/shapshape-1/Recruiter/releases/latest/download/repo.json`
3. Type `/xlplugins`, search for **Recruiter** and install it.

The GitHub repository must be public, or Dalamud cannot download from it.

## Use

1. Type `/recruit`, then press **Find players**. If nothing comes back, search in the game's Player Search window and the players show up in Recruiter by themselves.
   It searches every zone. The game returns at most 200 players at a time, so on a busy world it repeats the search by level and job, which can take a few minutes.
   **Refresh** searches again, updates the list and removes players who logged off. AFK players are yellow and at the bottom.
2. Green rows have not been contacted. Red rows have, and blue rows were invited to your Free Company. Orange means a message was tried but the game did not show it going out. This updates by itself, and right-click changes it by hand.
3. Click a column title to sort. Click a player, Shift+click for a range, or Ctrl+click to add and remove. There is no limit, but large batches make spam reports more likely.
4. Press a script button to send it to the selected players. **Message 1** and **Message 2** skip anyone already contacted. Messages go out one every 4 seconds.
5. When a player says yes, select only them and press **Recruit**. It finds them in Player Search, sends the Free Company invite, then sends a message explaining how to accept. Press it again to send a new invite if theirs expired.

When someone you contacted sends you a tell, they move to the top with a slow lavender glow (untick **Glow on replies** for a steady color) and with their reply showing, whatever the filters say. Any tell you send them, by button or by hand, counts as an answer. The Yes, No and Question labels are guesses from common English words. Select one player to read your conversation with them. The latest 30 tells with each contacted player are saved, on your computer only.

### Next Up

The big button at the top suggests one thing at a time: answer a reply, recruit someone who said yes, welcome a new member, send one follow-up after a day of silence, or message the best new player who is online. Nothing is sent until you click it. **Skip** moves on.

### Workflow

Below it, the workflow shows where the player is: **Message 1** or **Message 2**, then **More Info**, then **Recruit**. Scripts on the same step are versions of one message. They take turns, so the scoreboard can show which gets more replies, and clicking one uses it for the next message. **+ Step** adds a step. A player who says yes goes straight to **Recruit**.

When someone replies, the plugin reads the message and puts the best saved answer below the workflow. It allows for short forms and small typos. If you send a different answer instead, similar messages get that one next time. It compares words and does not use AI, so read it before you send it. Edit it and send it. Your edits are saved for the next person. **Next Up** then carries on with the workflow.

### AI replies (optional)

Under **AI, answers and more**, the **AI replies** tab can write an answer to each reply, in a style you choose. It first reads the **FC FAQ** tab, where you write everything about your Free Company, and it only promises what is there and in your saved answers. You check it, change it if you like, and send it. It needs your own Anthropic API key, which you pay for, and it is off until you paste one. The key is saved encrypted on your computer. While it is on, your conversations with players who reply go to Anthropic without their names. Without a key, the word matching above is used.

### Also

- **Fit** scores each player from 0 to 100: no Free Company, your home world, online, new, and your language. Free trial players get 0, because they cannot join.
- Right-click a player and choose **Do not contact**, and nothing here will message or invite them.
- Invited players are marked as joined when the game announces it, or once you open your Free Company member list. Right-click to do it by hand.
- **Mini window** (or `/recruit mini`) shows the reply count and the Next Up button.
- **AI, answers and more** also lets officers swap lists of who was contacted, by copy and paste. Conversations are never included.

Open **Edit scripts** to change a script, rename its button, delete it, or add as many more as you want.

**Hide players already in a Free Company** and **My home world only** are switched on every time the window opens.

The Recruit button needs a Free Company rank that can invite, a player on your home world who is online, and the English game client.

## Risk

Square Enix does not allow third-party tools, and unwanted tells can be reported as spam. Use this at your own risk.

## Publish an update

Raise `<Version>` in `Recruiter/Recruiter.csproj` and push to `main`. GitHub Actions builds it and publishes the release.

## Credits

The way to reach the game's invite menu was learned from [FCCommands](https://github.com/Solterax/FCCommands) by Solterax.
