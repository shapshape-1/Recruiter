# Recruiter

A Dalamud plugin for FFXIV that finds New Adventurers and Returners, remembers who you have contacted, and sends them one of two saved messages.

## Install

1. In game, type `/xlsettings` and open the **Experimental** tab.
2. Under **Custom Plugin Repositories**, add this address, press **+**, then save:
   `https://github.com/shapshape-1/Recruiter/releases/latest/download/repo.json`
3. Type `/xlplugins`, search for **Recruiter** and install it.

The GitHub repository must be public, or Dalamud cannot download from it.

## Use

1. Type `/recruit`, then press **Recruit**. If nothing comes back, search in the game's Player Search window and press **Import**.
2. Green rows have not been contacted. Red rows have. Amber means a message was tried but the game did not show it going out.
3. Click a player, Shift+click for a range, or Ctrl+click to add and remove. The limit is 10.
4. Pick one of the two messages, edit it if you like, and press **Message selected**. Messages go out one every 4 seconds, and **Stop** cancels the rest.

Contacted players cannot be selected again. Right-click a row to change its mark.

## Risk

Square Enix does not allow third-party tools, and unwanted tells can be reported as spam. Use this at your own risk.

## Publish an update

Raise `<Version>` in `Recruiter/Recruiter.csproj` and push to `main`. GitHub Actions builds it and publishes the release.
