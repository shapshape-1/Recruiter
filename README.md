# Recruiter

A Dalamud plugin for FFXIV that finds New Adventurers and Returners, remembers who you have contacted, and sends them your saved scripts.

## Install

1. In game, type `/xlsettings` and open the **Experimental** tab.
2. Under **Custom Plugin Repositories**, add this address, press **+**, then save:
   `https://github.com/shapshape-1/Recruiter/releases/latest/download/repo.json`
3. Type `/xlplugins`, search for **Recruiter** and install it.

The GitHub repository must be public, or Dalamud cannot download from it.

## Use

1. Type `/recruit`, then press **Find players**. If nothing comes back, search in the game's Player Search window and press **Import**.
   It searches every zone. The game returns at most 200 players at a time, so on a busy world it repeats the search by level and job, which can take a few minutes.
   **Refresh** searches again, updates the list and removes players who logged off. AFK players are yellow and at the bottom.
2. Green rows have not been contacted. Red rows have, and blue rows were invited to your Free Company. Orange means a message was tried but the game did not show it going out. This updates by itself, and right-click changes it by hand.
3. Click a column title to sort. Click a player, Shift+click for a range, or Ctrl+click to add and remove. The limit is 10.
4. Press a script button to send it to the selected players. **Initiate** skips anyone already contacted. Messages go out one every 4 seconds.
5. When a player says yes, select only them and press **Recruit**. It finds them in Player Search, sends the Free Company invite, then sends a message explaining how to accept. Press it again to send a new invite if theirs expired.

When someone you contacted sends you a tell, they move to the top with a slow lavender glow (untick **Glow on replies** for a steady color) and with their reply showing, whatever the filters say. Any tell you send them, by button or by hand, counts as an answer. The Yes, No and Question labels are guesses from common English words. Select one player to read your conversation with them. The latest 30 tells with each contacted player are saved, on your computer only.

Open **Edit scripts** to change a script, rename its button, delete it, or add as many more as you want.

**Hide players already in a Free Company** and **My home world only** are switched on every time the window opens.

The Recruit button needs a Free Company rank that can invite, a player on your home world who is online, and the English game client.

## Risk

Square Enix does not allow third-party tools, and unwanted tells can be reported as spam. Use this at your own risk.

## Publish an update

Raise `<Version>` in `Recruiter/Recruiter.csproj` and push to `main`. GitHub Actions builds it and publishes the release.

## Credits

The way to reach the game's invite menu was learned from [FCCommands](https://github.com/Solterax/FCCommands) by Solterax.
