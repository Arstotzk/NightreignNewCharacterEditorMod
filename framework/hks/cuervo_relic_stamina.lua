-- Cuervo relic: attack buff while stamina is at maximum.
-- Passive marker 710035 is on the player while the relic is worn; 710036 is a
-- 1 s +15% all-damage buff. Re-adding the same SpEffect refreshes it, so it
-- covers the hit that spends stamina but not the following hits. It does not
-- stack with itself (same ID).
--
-- env(1001) is current stamina (vanilla HKS uses it for costs and checks).
-- The maximum is learned from the highest value seen. Do not touch env(1001)
-- from Initialize: that runs before the player state is ready and crashes the
-- game on Continue.

CUERVO_RELIC_STAMINA_MARKER = 710035
CUERVO_RELIC_STAMINA_BUFF = 710036
CUERVO_RELIC_STAMINA_MAX = 0

CUERVO_RELIC_STAMINA_VANILLA_Update = Update
Update = function()
    if (env(1116, CUERVO_RELIC_STAMINA_MARKER) == TRUE or env(GetSpEffectID, CUERVO_RELIC_STAMINA_MARKER) == TRUE) then
        local stamina = env(1001)
        if stamina > CUERVO_RELIC_STAMINA_MAX then
            CUERVO_RELIC_STAMINA_MAX = stamina
        end
        if CUERVO_RELIC_STAMINA_MAX > 0 and stamina >= CUERVO_RELIC_STAMINA_MAX then
            act(AddSpEffect, CUERVO_RELIC_STAMINA_BUFF)
        end
    end
    return CUERVO_RELIC_STAMINA_VANILLA_Update()
end
