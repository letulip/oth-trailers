# 58 – the lines on the screen in Simplified Chinese (Overland Trailers 0.0.55)

The owner asked on 13 December 2026 to put Chinese in before the translator (vacheliu, who translated RealFuel, TireShop
and our cars) asks for it, and to give him a sheet of every line with our own Chinese in it to correct.

## How

- Every line the player sees goes through `Look.Say`, on the host and on a guest alike: a guest shows the host's English
  answer. So the line is put into Chinese there, by its English (`Chinese.Line` → `Zh.Line`), on the machine that shows it:
  a Chinese guest of an English host reads Chinese, and the other way round.
- `Pure/Zh.cs` holds the table: an ID, the English with `{names}` for what changes, the Chinese with the same names. The
  first entry that matches the whole line wins; `{reason}` (why a hitched trailer came off) is put into Chinese by the same
  table, `{livery}` by the liveries' names. A line no entry matches stays English.
- The settings file's comments switch to Chinese and back with the game's language (`Chinese.Describe`), as in RealFuel
  and TireShop.
- Chinese only while the game is in zh-Hans (the locale, not a string) and the HUD's font with its fallbacks has every
  character of the table; the log says which, once: «the game is in Simplified Chinese: the lines are in Chinese (…)».
- Words of the game's own zh-Hans tables: 拖车钩 tow bar, 修理包 repair kit, 兴趣点 point of interest, 小屋 cabin,
  涂装 livery, 主机 host, 梯子 ladder, 车顶 roof, 工具 tools. The rest is our first draft.
- `tools/check.py` fails when a line that reaches the screen has no entry (each string literal at `Notify`, `Look.Say`,
  a refusal's or a tent's say, the reasons of `Rig.Check`, its holes filled by a sample). Two stay English on purpose:
  the physics step's fault and a check's exception, for the log and the owner.
- Two lines were split into whole sentences for that check: the trailer's tools left (night/nights, kit/kits) and the
  hitch too high/low.

## The sheet

The owner's translation spreadsheet gets a sheet «Overland Trailers», built from the code by
`realfuel-translation/trailers-sheet/make_trailers.py`: the ID, the English, our Chinese (yellow, to correct), where in
the game, what each `{name}` is filled with. His corrections go back into `Zh.cs` by ID.

## To check in the game

- [ ] The game in Simplified Chinese: T behind the car, T to park, Shift+T, a refusal («Back up…»): the lines in Chinese,
      no boxes in place of characters; the log line above.
- [ ] The tools screen: the campfire and the repair kit out of the trailer – «拖车：还剩…».
- [ ] MelonPreferences.cfg: the [TestTrailer] comments in Chinese; back in English after switching the language back.
- [ ] Co-op: a guest in Chinese with a host in English sees the host's answers in Chinese.
