-- The departure animation graph selects its clips by IndexHero. It has
-- no Cuervo entry; use Guardian's clips just for the expedition departure.
local vanilla_exec_bird_act = ExecBirdAct
ExecBirdAct = function()
    if env(GetBirdEventID) == 4 and env(1116, CUERVO_DOUBLE_JUMP_SPEFFECT) == TRUE then
        SetVariable("IndexHero", HERO_TANK)
    end
    return vanilla_exec_bird_act()
end

local vanilla_update = Update
Update = function()
    vanilla_update()
    if env(1116, CUERVO_DOUBLE_JUMP_SPEFFECT) == TRUE
        and (env(GetBirdEventID) == 4
            or IsNodeActive("Departure_MoveStart_CMSG") == TRUE
            or IsNodeActive("Departure_MoveLoop Blend") == TRUE
            or IsNodeActive("Departure_FallStart_CMSG") == TRUE
            or IsNodeActive("Departure_FallLoop_CMSG") == TRUE
            or IsNodeActive("Departure_FallEnd_CMSG") == TRUE) then
        SetVariable("IndexHero", HERO_TANK)
    end
end
