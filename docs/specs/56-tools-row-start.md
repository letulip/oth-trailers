# 56 – the stick's start on the tools screen with empty slots (Overland Trailers 0.0.55)

The report came from a friend on 13 December 2026. When every tool slot of his car was empty, the stick on the tools
screen could not reach the chains (TireShop), the jerry can (RealFuel) or the trailer's campfire and repair kit.

## Cause, from the game's code

This is the beta of 5 December 2026, `ContextUIAvailableToolsPanel.Initialize`. At its end the game links its icons left
and right (`UIUtilities.SetHorizontalNavigation`) and puts the stick on the first of the slots that hold an item
(`EventSystem.SetSelectedGameObject`). This happens only when there is such a slot. With every slot empty, nothing is
chosen, so the stick has no starting point and no row to move along. Locked slots do not matter here; empty ones do.

## Now (`Pantry.Link`, `Pantry.Start`)

- On this player's car's panel on the tools screen, the row is always linked for the stick: every icon that can be
  chosen, the game's and every mod's. Before, this happened only with the trailer's icons shown. Without a trailer
  nearby, the chains and the jerry can are linked too.
- If nothing is chosen, or the chosen icon can no longer be chosen, the stick goes to the first icon of the row. This
  runs only while the screen is open: the panel is also filled again when a slot changes while driving.
- The game's own choice is kept whenever it made one.
- The log line is «trailer tools: the stick had nothing to start from (…): put on '<icon>'».

## Not changed

TireShop and RealFuel are separate mods. Without Overland Trailers installed, their icons still have this problem with
empty slots.

## To check in the game

- [ ] Use up or take out every tool from the car's slots, then open the tools screen. The stick stands on the first
      icon (the jerry can, the chains or the trailer's) and moves along the row and back.
- [ ] With tools in the slots: the stick starts on the first tool as before.
- [ ] With empty slots and no trailer nearby: the chains and the jerry can are reachable.
