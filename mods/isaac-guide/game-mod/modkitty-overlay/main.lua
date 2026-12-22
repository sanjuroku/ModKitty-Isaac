-- Writes the state of the run to this mod's save data, where the ModKitty guide window reads it. Runs console commands that the user clicks there.
local mod = RegisterMod("ModKitty Overlay", 1)
local json = require("json")
local last, order, known, frame, drawn = "", {}, {}, 0, 0
local hiddenItems = {}
local ran, answer, trouble = 0, "", ""
local question = Sprite()
question:Load("gfx/005.100_collectible.anm2", true)
question:ReplaceSpritesheet(1, "gfx/items/collectibles/questionmark.png")
question:LoadGraphics()

-- The second item of treasure rooms on the alternative path is shown as a question mark; it stays secret here too.
local function isQuestionMark(pickup)
    local seed = pickup.InitSeed
    if hiddenItems[seed] ~= nil then return hiddenItems[seed] end
    local sprite = pickup:GetSprite()
    local animation = sprite:GetAnimation()
    local hidden = false
    if Game():GetRoom():GetType() == RoomType.ROOM_TREASURE and (animation == "Idle" or animation == "ShopIdle") then
        question:SetFrame(animation, sprite:GetFrame())
        hidden = true
        for x = -1, 1 do
            for y = -40, 10, 3 do
                local a, b = question:GetTexel(Vector(x, y), Vector(0, 0), 1, 1), sprite:GetTexel(Vector(x, y), Vector(0, 0), 1, 1)
                if a.Red ~= b.Red or a.Green ~= b.Green or a.Blue ~= b.Blue then hidden = false end
            end
        end
    end
    hiddenItems[seed] = hidden
    return hidden
end

local function configName(kind, id)
    local config = Isaac.GetItemConfig()
    local item = kind == "c" and config:GetCollectible(id) or kind == "t" and config:GetTrinket(id)
    return item and item.Name or ""
end

-- The explanation that the mod "External Item Descriptions" gives at this moment, in Chinese; its own language is back before it draws again.
local function chinese(ask)
    if type(EID) ~= "table" or not EID.getDescriptionObj or not EID.player or not EID.Config then return nil end
    local language = EID.Config["Language"]
    EID.Config["Language"] = "zh_cn"
    local ok, answer = pcall(ask)
    EID.Config["Language"] = language
    return ok and answer or nil
end
-- That mod's short forms of the arrows; other control characters have no place in the saved text.
local function clean(text)
    if type(text) ~= "string" or text == "" then return nil end
    return (text:gsub("\1", "↑"):gsub("\2", "↓"):gsub("%c", function(c) return c == "\n" and c or "" end))
end
local function explain(entity)
    return clean(chinese(function() return EID:getDescriptionObj(entity.Type, entity.Variant, entity.SubType, entity).Description end))
end

-- What other mods add to the game: the names and texts they gave to "External Item Descriptions", and where the picture is.
local function added()
    local list, config = {}, Isaac.GetItemConfig()
    local function look(kind, variant, first, size, get)
        for id = first, size - 1 do
            local item = get(id)
            if item and not item.Hidden then
                local data = chinese(function() return EID:getDescriptionData(5, variant, id) end) or {}
                table.insert(list, { k = kind .. id, n = item.Name, t = clean(data[2]), d = clean(data[3]), g = kind ~= "k" and item.GfxFileName or nil })
            end
        end
    end
    look("c", 100, CollectibleType.NUM_COLLECTIBLES, config:GetCollectibles().Size, function(id) return config:GetCollectible(id) end)
    look("t", 350, TrinketType.NUM_TRINKETS, config:GetTrinkets().Size, function(id) return config:GetTrinket(id) end)
    look("k", 300, Card.NUM_CARDS, config:GetCards().Size, function(id) return config:GetCard(id) end)
    return list
end
local function roomItems(player)
    local list = {}
    local blind = Game():GetLevel():GetCurses() & LevelCurse.CURSE_OF_BLIND ~= 0
    local kinds = { [PickupVariant.PICKUP_COLLECTIBLE] = "c", [PickupVariant.PICKUP_TRINKET] = "t", [PickupVariant.PICKUP_TAROTCARD] = "k", [PickupVariant.PICKUP_PILL] = "p" }
    for _, entity in ipairs(Isaac.FindByType(EntityType.ENTITY_PICKUP)) do
        local kind, id, pickup = kinds[entity.Variant], entity.SubType, entity:ToPickup()
        if kind and pickup and id > 0 then
            local hidden = kind == "c" and (blind or isQuestionMark(pickup))
            local shade = kind == "p" and id & 2047 or nil
            if kind == "t" then id = id & 32767 end
            if kind == "p" then
                local pool = Game():GetItemPool()
                local color = id & 2047
                hidden = not pool:IsPillIdentified(color)
                id = hidden and 0 or pool:GetPillEffect(color, player)
            end
            table.insert(list, { k = kind, id = hidden and 0 or id, hidden = hidden, price = pickup.Price, n = hidden and "" or configName(kind, id), c = shade, d = not hidden and explain(entity) or nil })
        end
    end
    return list
end

local function flag(id) return Game():GetStateFlag(id) end

-- One digit for each item from 1 on, and the charges of the active ones.
local quality, charges, others
local function facts()
    if quality then return end
    local config, q = Isaac.GetItemConfig(), {}
    charges = {}
    for id = 1, config:GetCollectibles().Size - 1 do
        local item = config:GetCollectible(id)
        table.insert(q, item and item.Quality or "-")
        if item and item.Type == ItemType.ITEM_ACTIVE and item.ChargeType == 0 then table.insert(charges, { id, item.MaxCharges }) end
    end
    quality = table.concat(q)
    local ok, list = pcall(added)
    others = ok and list or {}
end

local function snapshot()
    facts()
    local game = Game()
    local level, player = game:GetLevel(), Isaac.GetPlayer(0)
    local config = Isaac.GetItemConfig()
    local s = {
        v = 1, run = 1, ran = ran, answer = answer, trouble = trouble, reads = 2, quality = quality, charges = charges, others = others, char = player:GetPlayerType(), difficulty = game.Difficulty, challenge = Isaac.GetChallenge(),
        stage = level:GetStage(), stageType = level:GetStageType(), floor = level:GetName(), ascent = level:IsAscent(),
        minutes = game.TimeCounter // 1800, seed = game:GetSeeds():GetStartSeedString(),
        bossRush = flag(GameStateFlag.STATE_BOSSRUSH_DONE), hush = flag(GameStateFlag.STATE_BLUEWOMB_DONE),
        coins = player:GetNumCoins(), bombs = player:GetNumBombs(), keys = player:GetNumKeys(),
        room = roomItems(player), items = {}, trinkets = {}, cards = {}, pills = {}, colors = {}, forms = {}, had = {}
    }
    s.stats = { player.Damage, 30 / (player.MaxFireDelay + 1), player.MoveSpeed, player.TearRange / 40, player.ShotSpeed, player.Luck }
    for i, value in ipairs(s.stats) do s.stats[i] = math.floor(value * 100 + 0.5) / 100 end
    s.angel = math.floor(level:GetAngelRoomChance() * 100 + 0.5)

    local counts = {}
    for i = 0, game:GetNumPlayers() - 1 do
        local p = Isaac.GetPlayer(i)
        for id = 1, config:GetCollectibles().Size - 1 do
            if config:GetCollectible(id) then
                local n = p:GetCollectibleNum(id, true)
                if n > 0 then counts[id] = (counts[id] or 0) + n end
            end
        end
        for id = 1, config:GetTrinkets().Size - 1 do
            if config:GetTrinket(id) and p:GetTrinketMultiplier(id) > 0 then table.insert(s.trinkets, { id = id, n = configName("t", id) }) end
        end
        for slot = 0, 3 do
            local card, pill = p:GetCard(slot), p:GetPill(slot)
            if card > 0 then table.insert(s.cards, card) end
            if pill > 0 then
                table.insert(s.colors, pill & 2047)
                local pool = game:GetItemPool()
                table.insert(s.pills, pool:IsPillIdentified(pill & 2047) and pool:GetPillEffect(pill & 2047, p) or -1)
            end
        end
        for form = 0, 13 do if p:HasPlayerForm(form) then table.insert(s.forms, form) end end
    end
    -- In the order they were picked up
    local new = {}
    for id in pairs(counts) do if not known[id] then known[id] = true; table.insert(new, id) end end
    table.sort(new)
    for _, id in ipairs(new) do table.insert(order, id) end
    for _, id in ipairs(order) do if counts[id] then table.insert(s.items, { id = id, count = counts[id], n = configName("c", id) }) elseif config:GetCollectible(id) and config:GetCollectible(id).Type == ItemType.ITEM_ACTIVE then table.insert(s.had, id) end end
    return s
end

local function write(text)
    if text == last then return end
    last = text
    mod:SaveData(text)
end

-- The window writes its latest commands to the saved data of the mod "ModKitty Commands": [ [number, command], ... ], the numbers only grow.
local function commands()
    local text = ""
    local ok, list = pcall(function()
        text = ModKittyCommands()
        return text ~= "" and json.decode(text) or {}
    end)
    trouble = ok and "" or tostring(list) .. " in " .. #text .. " characters"
    return ok and type(list) == "table" and list or {}
end
local function runCommands()
    local before = ran
    for _, c in ipairs(commands()) do
        if c[1] > ran then
            ran = c[1]   -- first, because a command may start a new run
            local ok, text = pcall(Isaac.ExecuteCommand, c[2])
            answer = tostring(text or "")
        end
    end
    return ran ~= before
end
local function report()
    local ok, result = pcall(function() return json.encode(snapshot()) end)
    write(ok and result or json.encode({ v = 1, run = 1, error = tostring(result) }))
end

mod:AddCallback(ModCallbacks.MC_POST_UPDATE, function()
    frame = frame + 1
    if frame % 15 == 0 then report() end   -- twice a second
end)
-- The game stands still while it is paused or behind another window, but it goes on drawing.
mod:AddCallback(ModCallbacks.MC_POST_RENDER, function()
    drawn = drawn + 1
    if drawn % 12 == 0 and runCommands() then report() end
end)
mod:AddCallback(ModCallbacks.MC_POST_GAME_STARTED, function(_, continued)
    order, known, hiddenItems, frame, quality = {}, {}, {}, 0, nil
    for _, c in ipairs(commands()) do if c[1] > ran then ran = c[1] end end   -- clicked before this run
end)
mod:AddCallback(ModCallbacks.MC_POST_NEW_ROOM, function() hiddenItems = {} end)
mod:AddCallback(ModCallbacks.MC_PRE_GAME_EXIT, function() write(json.encode({ v = 1, run = 0 })) end)
