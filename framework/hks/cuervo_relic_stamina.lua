-- Full Breath: keep one HUD buff while full. The invisible grace timer is
-- started on spending stamina, never by refreshing the visible effect.
CUERVO_RELIC_STAMINA_MARKER = 710035
CUERVO_RELIC_STAMINA_BUFF = 710036
CUERVO_RELIC_STAMINA_GRACE = 710043
CUERVO_RELIC_STAMINA_WAS_FULL = FALSE
CUERVO_RELIC_STAMINA_MAX = 0

CUERVO_RELIC_STAMINA_VANILLA_Update = Update
Update = function()
    local buff = env(GetSpEffectID, CUERVO_RELIC_STAMINA_BUFF)
    if env(GetSpEffectID, CUERVO_RELIC_STAMINA_MARKER) == TRUE then
        -- Player stats are ready in Update, not in Initialize.
        local stamina = env(1001)
        if stamina > CUERVO_RELIC_STAMINA_MAX then
            CUERVO_RELIC_STAMINA_MAX = stamina
        end
        if stamina > 0 and stamina >= CUERVO_RELIC_STAMINA_MAX then
            if buff == FALSE then
                act(AddSpEffect, CUERVO_RELIC_STAMINA_BUFF)
            end
            if CUERVO_RELIC_STAMINA_WAS_FULL == FALSE and env(GetSpEffectID, CUERVO_RELIC_STAMINA_GRACE) == TRUE then
                act(ClearSpEffect, CUERVO_RELIC_STAMINA_GRACE)
            end
            CUERVO_RELIC_STAMINA_WAS_FULL = TRUE
        elseif CUERVO_RELIC_STAMINA_WAS_FULL == TRUE then
            act(AddSpEffect, CUERVO_RELIC_STAMINA_GRACE)
            CUERVO_RELIC_STAMINA_WAS_FULL = FALSE
        elseif buff == TRUE and env(GetSpEffectID, CUERVO_RELIC_STAMINA_GRACE) == FALSE then
            act(ClearSpEffect, CUERVO_RELIC_STAMINA_BUFF)
        end
    else
        if buff == TRUE then
            act(ClearSpEffect, CUERVO_RELIC_STAMINA_BUFF)
        end
        CUERVO_RELIC_STAMINA_WAS_FULL = FALSE
        CUERVO_RELIC_STAMINA_MAX = 0
    end
    return CUERVO_RELIC_STAMINA_VANILLA_Update()
end
