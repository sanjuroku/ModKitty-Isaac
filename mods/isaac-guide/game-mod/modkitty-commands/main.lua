-- Hands the commands of the ModKitty guide window to the mod "ModKitty Overlay". It is a mod of its own because each mod has one file
-- of saved data and the other one is written by the game. The game opens this file anew for each LoadData; what "include" gives stays as it was.
local mod = RegisterMod("ModKitty Commands", 1)
function ModKittyCommands() return mod:HasData() and mod:LoadData() or "" end
