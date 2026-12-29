# Recruiter

A Dalamud plugin for FFXIV that finds New Adventurers and Returners, remembers who you have contacted, and sends them your saved scripts.

## Install

1. In game, type `/xlsettings` and open the **Experimental** tab.
2. Under **Custom Plugin Repositories**, add this address, press **+**, then save:
   `https://github.com/shapshape-1/Recruiter/releases/latest/download/repo.json`
3. Type `/xlplugins`, search for **Recruiter** and install it.

The GitHub repository must be public, or Dalamud cannot download from it.

## Use

Type `/recruit` to open Recruiter. Not sure what to do? The blue **Next** line above the list always tells you the next step. **How to use** opens the full instructions, and pointing at a button or menu item explains what it does.

### Find people

1. Press **Find players**. Recruiter searches all zones at once. This usually takes less than a minute, or longer on a busy world. **Stop search** ends it early and keeps everyone found so far.
2. Later, press **Refresh** to add more people to the same list. Nobody is removed.
3. Press **Deep search** to check every location in the game's Player Search window one by one, and add anyone the quick search missed. This takes longer, and it ends by telling you how many people the quick search missed. Point at the button to see the last few results, or open **AI, answers and more** > **Scoreboard** for the totals. If they are often 0, you do not need it.
4. To start over, press **Find players** again. It asks before it replaces your list.

Your list is saved when you close the game. People who were not seen online for 14 days leave it. Starting a new list never deletes your conversations or who you contacted.

### Look someone up

The **Database** tab has everyone you ever found or contacted, and nobody leaves it. Click a name to see what you sent them and read your conversation, up to the latest 200 lines. The box above the list finds names, worlds, zones, FC tags and words from a conversation. Click a column title to sort. Everything is saved on your own computer.

People you never contacted who are in a Free Company, from another world or on a free trial are marked **Do not contact** after each search. When a later search finds that someone left their Free Company or bought the game, the mark goes away by itself. To undo it sooner, right-click them and choose **Allow contact again**. Marks you set yourself always stay.

If nobody is found, press Search in the game's own Player Search window, and those players show up in Recruiter.

### Message people

1. Click a player to select them. Hold **Ctrl** and click to select more, or hold **Shift** and click to select everyone in between.
2. Right-click anyone you selected and choose a message. It goes to everyone selected, one every 4 seconds. Your opening messages skip people you already contacted.
3. When someone replies, they move to the **Talking** tab, which flashes until you answer.
4. Click their name to read the conversation. Type in the box at the bottom and press **Enter** to answer.

You can send messages during a search, and while a batch is still going out: a message to one person goes next, and a message to a group goes after the batch. Large batches make spam reports more likely.

### Invite people

1. When someone says yes, right-click them and choose **Invite to FC**. Recruiter sends the invite and a message about how to accept it.
2. If the invite expired, choose it again. If they cannot find it, choose **Send How to accept the invite**.
3. When they join, press **Welcome in FC chat** above the list. This also marks them as recruited.

They must be online and from your home world, your FC rank must be allowed to invite, and your game must be in English. You can invite while a search runs or a batch of messages is being sent: they pause for the invite and then go on by themselves. If the invite does not work, invite them yourself in the game within 3 minutes, and Recruiter still marks them and sends the instructions.

### When someone says no or goes quiet

- **They say no:** right-click them and choose **Send Polite goodbye**, then **Do not contact**. Recruiter will not message or invite them again.
- **They do not answer:** after a day, they show up on **Talking** as **Follow up?** if the latest search found them online. You can send one follow-up.
- **You are done with them:** choose **More** > **Done talking**. They come back if they write again. Conversations also leave the tab after a week of silence.

### What the colors and labels mean

- **Green, No:** you have not contacted them yet.
- **Red, Yes:** you already contacted them.
- **Blue:** you invited them, or they joined.
- **Orange, Unconfirmed:** your message may not have arrived.
- **Yellow:** they are AFK.
- **Red name:** they are on a free trial and cannot join.
- **Free trial:** Yes or No is what the game said in the last search that found them. A question mark means no search ever found them.
- **Seen 2h ago:** the latest search did not find them, so they are probably offline.
- **Fit:** how good a match they are, from 0 to 100. Point at the number to see why.

The best matches are on top. People who are probably offline come after everyone who is online, then free trial players, then people you already contacted. Click a column title to sort another way.

### Find someone who is hidden

The three **Hide** and **home world** checkboxes above the list are ticked every time you open the window. Untick them to see more people. To find one person, type their name in **Find someone by name**, which ignores the checkboxes.

### Messages and answers

**Edit messages** in the right-click menu changes, adds and deletes messages. Nothing is ever sent by itself.

When someone replies, right-click them and choose **Recommended response**. It puts an answer in the box at the bottom, where you edit it and press **Enter** to send it. **Write another response** asks the AI for a new one, and **Saved answers** puts one of your own there. **Send Polite goodbye** goes straight to someone who is not interested.

Without the AI, the recommendation is your best saved answer. The plugin compares words, allows for short forms and small typos, so read it before you send it. If you pick a different saved answer, similar messages get that one next time. Change the answers under **AI, answers and more**.

### AI replies (optional)

Under **AI, answers and more**, the **AI replies** tab can write an answer to each reply, in a style you choose. It first reads the **FC FAQ** tab, where you write everything about your Free Company, and it only promises what is there and in your saved answers. You check it, change it if you like, and send it. It needs your own Anthropic API key, which you pay for, and it is off until you paste one. The key is saved encrypted on your computer. While it is on, your conversations with players who reply go to Anthropic without their names. **Try it** answers a question you type as if a player had asked it, and nothing is sent in game. Correct the answer and press **Teach the AI this**, and it reads your version before every later reply. Below that, the AI can ask you instead: it makes 5 questions a player might have, with the answers filled in from the FAQ, for you to correct and teach. A question the FAQ does not cover is left empty for you. Without a key, the word matching above is used.

### Also

- Yes, No and Question next to a reply are guesses from common words, so read the message yourself.
- Recruiter notices when someone you invited joins, from the game's announcement or when you open your Free Company member list. To mark them yourself, right-click them and choose **Mark as recruited**.
- Under **AI, answers and more** > **Share**, officers can swap lists of who was contacted, so nobody gets messaged twice. Conversations are never included.
- The latest 30 messages with each player you contacted are saved, on your computer only.

## Risk

Square Enix does not allow third-party tools, and unwanted tells can be reported as spam. Use this at your own risk.

## Publish an update

Raise `<Version>` in `Recruiter/Recruiter.csproj` and push to `main`. GitHub Actions builds it and publishes the release.

## Credits

The way to reach the game's invite menu was learned from [FCCommands](https://github.com/Solterax/FCCommands) by Solterax.
