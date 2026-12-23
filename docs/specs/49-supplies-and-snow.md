# 49 – a campfire and a repair kit out of the trailer, and snow on a parked one (Overland Trailers 0.0.50)

From the owner's playtest of 0.0.49, 11 December 2026 (Latest (98).log): «колеса на стоячем прицепе и сам прицеп под
идущим снегом не покрываются снегом, как сама машина», and an idea – the trailer in place of the camp and the toolbox,
with more uses on a bigger trailer.

## The campfire and the repair kit

- With your own trailer hitched, or parked within 15 m of your car, the game's tools screen has two icons more at the end
  of your car's panel: the game's campfire and the game's repair kit, under each how many the trailer still has.
- Nights: S 3, M 4, L 6. Repairs: S 2, M 3, L 5 (`TrailerNights`, `TrailerRepairKits`; `TrailerTools = false` takes the
  icons off).
- They are the game's own camp and repair. The car's slots and what is in them are not used, and the game's save is not
  touched: what was used is in `UserData/TestTrailer/Supplies.cfg`, a line a profile.
- Restocked where the game refills the car's tools: at points of interest and cabins, with the trailer or without it. A
  trailer brought along by a portal, taken away or changed for another size is not a new stock: what was used stays used.

### How

`Pantry.cs`, after RealFuel's jerry cans and TireShop's chains on the same screen: a postfix of
`ContextUIAvailableToolsPanel.Initialize` copies the panel's own icon. Pressed, it calls the panel's own
`PerformOperation` (`OpenCampUI`, `OpenRepairingUI`) with item id 0. Read in the build of 5 December 2026: the id goes
into `StateCampTool.consumableItemId` and `StateCarRepair.repairKitID`, and both are read in one place only, for
`CarInventory.RPC_ConsumeItem`, which empties the slot that holds the id. An empty slot holds 0, so nothing is spent.

The same 0 is how a camp and a repair of ours are told from the game's: one is counted in the postfix of
`StateCampTool.PerformObjectPlacement` or `StateCarRepair.HealPlayer`. The refill is a postfix of
`CarNetworkedMaterialManager.CleanOnPointOfInterestArrival`, which the game calls where it refills the tools on arriving
(a point of interest, a cabin) and not where it only puts the car back. Without any of these methods in a build of the
game there are no icons.

0.0.51: in 0.0.50 the stick went past both icons. RealFuel's and TireShop's postfixes ran after ours, and RealFuel links
the game's last tool straight to its jerry can. Ours now runs last, and links the whole row, icon by icon, as it stands.

## Snow on a parked trailer

Hitched, the trailer wears everything its car does. Parked, nothing was copied, on purpose, to keep it as dirty as it was
left; so no snow fell on it either. Now the game's snow and rain amounts follow the owner's car while it is within 100 m,
on the body, the wheels and the spare; wet only dries off with the car's. Dust, mud, sand and scratches stay as they were.
With the car away the trailer keeps what it has (`ParkedWeather.cs`, `Pure/Weathering.cs`).

A guest's copy of a hitched trailer now gets its wheels' and spare's dirt and snow too, not the body's only.

## To check in the game

- [ ] Snow falling on a parked trailer: body, wheels and spare go white with the car, and clear with it.
- [ ] The two icons, in their place after the game's tools and other mods', with the mouse and with the stick.
- [ ] A camp and a repair out of the trailer: the number goes down, the car's own stay.
- [ ] All used: the icon dimmed, and the game says so. Restocked at a point of interest.
- [ ] Two players: each has their own trailer's; the friend sees the camp and can be repaired.

The log says `trailer tools:` and `parked in the weather:`.
