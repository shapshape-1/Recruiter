# Recruiter

A Dalamud plugin for FFXIV that finds New Adventurers and Returners, remembers who you have contacted, and sends them your saved scripts.

## Install

1. In game, type `/xlsettings` and open the **Experimental** tab.
2. Under **Custom Plugin Repositories**, add this address, press **+**, then save:
   `https://github.com/shapshape-1/Recruiter/releases/latest/download/repo.json`
3. Type `/xlplugins`, search for **Recruiter** and install it.

The GitHub repository must be public, or Dalamud cannot download from it.

## Use

The **Next** line above the list always says what to do now. **How to use** opens the steps, what the colors and labels mean, what each right-click item does, and fixes for common problems. It opens by itself the first time. Hover over a right-click item to see what it does.

1. Type `/recruit`, then press **Find players**. If nothing comes back, search in the game's Player Search window and the players show up in Recruiter by themselves.
   It searches every zone at once, then each area in the game's Player Search list one by one, and adds anyone who is not on the list yet. The game returns at most 200 players at a time, so on a busy world it repeats the search by level and job. All of this takes around 5 minutes, longer on a busy world. You can send messages while it runs, but invites have to wait. **Stop search** ends it at any time and keeps everyone found so far. The result says how many players only showed up when checking each zone.
   A name left in the Player Search window is cleared first.
   Your list is saved, also when you close the game. **Refresh** adds new people to it and updates who is online, and removes nobody. **Find players** starts a new list, and asks first if you already have one. Your contact history is kept either way.
   Players the latest search did not find show when they were last seen and are listed below everyone who is around. They leave the list after 14 days.
   The best Fit is on top, then by name. Free trial players come after everyone who can join, and players you already contacted are at the very bottom. AFK players are yellow.
2. Green rows have not been contacted. Red rows have, and blue rows were invited to your Free Company. Orange means a message was tried but the game did not show it going out. This updates by itself, and right-click changes it by hand.
3. Click a column title to sort. Click a player, Shift+click for a range, or Ctrl+click to add and remove. There is no limit, but large batches make spam reports more likely.
4. Right-click a player and pick a message to send. With several selected, right-click one of them and it goes to all of them, one every 4 seconds. The other items in that menu work on everyone selected too, except invites, which go out one at a time. Your opening messages skip anyone already contacted.
5. When a player says yes, right-click them and choose **Invite to FC**. It finds them in Player Search, sends the Free Company invite, then sends a message explaining how to accept, and marks them as invited. Do it again to send a new invite if theirs expired. If the game's menu does not open as expected, invite them by hand within three minutes, and it still marks them and sends the message.
6. Once they joined, press **Welcome in FC chat** above the list. If they ask what to do with the invite, **Send How to accept the invite** tells them. **Edit messages** in the same menu changes these texts.

When someone you contacted sends you a tell, they move to the **Talking** tab, which flashes until everyone there has an answer (untick **Glow on replies** for a steady color). Players you invited stay there until you welcome them in Free Company chat. People also leave it when you mark them as recruited or as do not contact, or after a week of silence. **More** > **Done talking** takes them off too. A new reply brings them back, except after **Do not contact**. New members do not go back to **Players**. Players who are online in your latest search, got a message a day or more ago and never answered are at the bottom, marked **Follow up?**. Right-click them and choose **Send Follow-up**, which is offered once. Highlight someone to read the conversation, and type in the box below it to answer. Any tell you send them, by button or by hand, counts as an answer. The Yes, No and Question labels are guesses from common English words. Select one player to read your conversation with them. The latest 30 tells with each contacted player are saved, on your computer only.

### Messages and answers

**Edit messages** in the right-click menu changes, adds and deletes messages. Nothing is ever sent by itself.

When someone replies, right-click them and choose **Recommended response**. It puts an answer in the box at the bottom, where you edit it and press **Enter** to send it. **Write another response** asks the AI for a new one, and **Saved answers** puts one of your own there. **Send Polite goodbye** goes straight to someone who is not interested.

Without the AI, the recommendation is your best saved answer. The plugin compares words, allows for short forms and small typos, so read it before you send it. If you pick a different saved answer, similar messages get that one next time. Change the answers under **AI, answers and more**.

### AI replies (optional)

Under **AI, answers and more**, the **AI replies** tab can write an answer to each reply, in a style you choose. It first reads the **FC FAQ** tab, where you write everything about your Free Company, and it only promises what is there and in your saved answers. You check it, change it if you like, and send it. It needs your own Anthropic API key, which you pay for, and it is off until you paste one. The key is saved encrypted on your computer. While it is on, your conversations with players who reply go to Anthropic without their names. **Try it** answers a question you type as if a player had asked it, and nothing is sent in game. Correct the answer and press **Teach the AI this**, and it reads your version before every later reply. Below that, the AI can ask you instead: it makes 5 questions a player might have, with the answers filled in from the FAQ, for you to correct and teach. A question the FAQ does not cover is left empty for you. Without a key, the word matching above is used.

### Also

- **Fit** scores each player from 0 to 100: no Free Company, your home world, online, new, and your language. Free trial players get 0, because they cannot join. They are shown in red, below everyone who can join. Hover over the number to see why someone got their score.
- Right-click a player and choose **Do not contact**, and nothing here will message or invite them. They leave **Talking** and stay off it, even when they write again.
- Invited players are marked as joined when the game announces it, or once you open your Free Company member list. A button above the list then lets you welcome them in Free Company chat. Right-click and choose **Mark as recruited** to do it by hand. Messages to a group skip invited and recruited players.
- **AI, answers and more** also lets officers swap lists of who was contacted, by copy and paste. Conversations are never included.

**Find someone by name** on the **Players** tab looks through your list and everyone you ever contacted, whatever the filters hide.

**Hide contacted and free trial**, **Hide players already in a Free Company** and **My home world only** are switched on every time the window opens.

Inviting needs a Free Company rank that can invite, a player on your home world who is online, and the English game client.

## Risk

Square Enix does not allow third-party tools, and unwanted tells can be reported as spam. Use this at your own risk.

## Publish an update

Raise `<Version>` in `Recruiter/Recruiter.csproj` and push to `main`. GitHub Actions builds it and publishes the release.

## Credits

The way to reach the game's invite menu was learned from [FCCommands](https://github.com/Solterax/FCCommands) by Solterax.
