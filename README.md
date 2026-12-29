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
   A name left in the Player Search window is cleared first.
   **Refresh** searches again, updates the list and removes players who logged off. The best Fit is on top, then by name. Free trial players come after everyone who can join, and players you already contacted are at the very bottom. AFK players are yellow.
2. Green rows have not been contacted. Red rows have, and blue rows were invited to your Free Company. Orange means a message was tried but the game did not show it going out. This updates by itself, and right-click changes it by hand.
3. Click a column title to sort. Click a player, Shift+click for a range, or Ctrl+click to add and remove. There is no limit, but large batches make spam reports more likely.
4. Pick a message in the workflow bar and press **Send**. **Message 1** and **Message 2** skip anyone already contacted. Messages go out one every 4 seconds.
5. When a player says yes, right-click them and choose **Invite to FC**. It finds them in Player Search, sends the Free Company invite, then sends a message explaining how to accept, and marks them as invited. Do it again to send a new invite if theirs expired. If the game's menu does not open as expected, invite them by hand within three minutes, and it still marks them and sends the message.
6. Once they joined, right-click them and choose **Welcome in FC chat**. If they ask what to do with the invite, **Send How to accept the invite** tells them. **Edit messages** in the same menu changes these texts.

When someone you contacted sends you a tell, they move to the **Talking** tab, which flashes until everyone there has an answer (untick **Glow on replies** for a steady color). It also holds everyone you invited and new members. People leave it after a week of silence, or when you right-click them and choose **Done talking**. A new reply brings them back. New members do not go back to **Players**. Highlight someone to read the conversation, and type in the box below it to answer. Any tell you send them, by button or by hand, counts as an answer. The Yes, No and Question labels are guesses from common English words. Select one player to read your conversation with them. The latest 30 tells with each contacted player are saved, on your computer only.

### Next Up

The big button at the top suggests one thing at a time. On **Talking**: answer a reply, invite someone who said yes, or welcome a new member. On **Players**: message the best new player who is online, or send one follow-up after a day of silence. Nothing is sent until you click it. **Skip** moves on.

### Workflow

Below it, the workflow shows where the player is: **Message 1** or **Message 2**, then **More Info**, then any steps you add. Scripts on the same step are versions of one message. They take turns, so the scoreboard can show which gets more replies, and picking one uses it for the next message. Pick any message and press **Send** to send it to the selected players. You can also right-click a player to send them any message, or choose **Recommended response** to open the suggested answer to what they last said. Right-click a message to edit, send, compare or delete it, and drag it to change the order. **+ Step** adds a step. Messages outside the workflow and **Follow-up** are on the line below.

After a message goes out, the workflow stays with that player and points at the step that is up next, but waits for their reply before suggesting to send it. If they say yes, a button to invite them appears. If they want to hear more, the next step does. If they say anything else, no step is suggested and a suggested reply opens below, to edit, send or skip.

The suggestion is your best saved answer. The plugin compares words, allows for short forms and small typos, and does not use AI, so read it before you send it. If you send a different answer instead, similar messages get that one next time. Your edits are saved for the next person.

### AI replies (optional)

Under **AI, answers and more**, the **AI replies** tab can write an answer to each reply, in a style you choose. It first reads the **FC FAQ** tab, where you write everything about your Free Company, and it only promises what is there and in your saved answers. You check it, change it if you like, and send it. It needs your own Anthropic API key, which you pay for, and it is off until you paste one. The key is saved encrypted on your computer. While it is on, your conversations with players who reply go to Anthropic without their names. **Try it** answers a question you type as if a player had asked it, and nothing is sent in game. Correct the answer and press **Teach the AI this**, and it reads your version before every later reply. Without a key, the word matching above is used.

### Also

- **Fit** scores each player from 0 to 100: no Free Company, your home world, online, new, and your language. Free trial players get 0, because they cannot join. They are shown in red, below everyone who can join. Hover over the number to see why someone got their score.
- Right-click a player and choose **Do not contact**, and nothing here will message or invite them.
- Invited players are marked as joined when the game announces it, or once you open your Free Company member list. Right-click to do it by hand.
- **AI, answers and more** also lets officers swap lists of who was contacted, by copy and paste. Conversations are never included.

**Hide players already in a Free Company** and **My home world only** are switched on every time the window opens.

Inviting needs a Free Company rank that can invite, a player on your home world who is online, and the English game client.

## Risk

Square Enix does not allow third-party tools, and unwanted tells can be reported as spam. Use this at your own risk.

## Publish an update

Raise `<Version>` in `Recruiter/Recruiter.csproj` and push to `main`. GitHub Actions builds it and publishes the release.

## Credits

The way to reach the game's invite menu was learned from [FCCommands](https://github.com/Solterax/FCCommands) by Solterax.
