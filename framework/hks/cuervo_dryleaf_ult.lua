-- Cuervo ultimate "Dryleaf Whirlwind" (ER DLC skill 2000, hkx a858_040000 from
-- MoreWeapons). Vanilla ExecAttack does not know Cuervo, so the ultimate
-- request is handled here, like the character skill in cuervo_mist_raven.lua.
--
-- The animation is played as gesture 96: the behavior graph has a clip for
-- a000_080960, but NR has no GestureParam row 96, so no player can use it.
-- heroes/cuervo/hero.json animImport copies a858 40000 into a00 80960 with:
-- - judges 2130-2133 -> 7990-7993 (BehaviorParam_PC 600000990-993, body
--   hits with high stance damage, like Wylder's ultimate);
-- - events 1000 (spend 100% of the ultimate gauge) + 1002, as vanilla ultimates.
-- SpEffect CUERVO_ULT_ACTIVE_SPEFFECT: hero_select.dll keeps Cuervo invincible.

CUERVO_ULT_ACTIVE_SPEFFECT = 710005
CUERVO_ULT_GESTURE = 96
-- Calibration knob (frames at 60 fps): no input cancels until the landing
-- recovery (a858 cancel windows open at 2.233 s).
-- ponytail: frame count, not seconds; below 60 fps the lock gets longer.
CUERVO_ULT_LOCK_FRAMES = 134
CUERVO_ULT_ACTIVE = FALSE
CUERVO_ULT_FRAME = 0

CUERVO_DRYLEAF_VANILLA_ExecAttack = ExecAttack
ExecAttack = function(r1, r2, l1, l2, b1, b2, is_guard, blend_type, artsr1, artsr2, is_stealth_rolling)
    if env(1116, CUERVO_DOUBLE_JUMP_SPEFFECT) == TRUE and CUERVO_ULT_ACTIVE == FALSE
        and CUERVO_RAVEN_ACTIVE == FALSE
        and GetAttackRequest(is_guard) == ATTACK_REQUEST_ULTRA then
        act(AddSpEffect, CUERVO_ULT_ACTIVE_SPEFFECT)
        if GetVariable("IsLockon") == true then
            act(TurnToLockonTargetImmediately, 0)
        end
        SetAIActionState()
        SetVariable("GestureID", CUERVO_ULT_GESTURE)
        ExecEventHalfBlend(Event_GestureLoopStart, ALLBODY)
        CUERVO_ULT_ACTIVE = TRUE
        CUERVO_ULT_FRAME = 0
        return TRUE
    end
    return CUERVO_DRYLEAF_VANILLA_ExecAttack(r1, r2, l1, l2, b1, b2, is_guard, blend_type, artsr1, artsr2, is_stealth_rolling)
end

-- Gesture 96 is only ever ours: no cancels while locked, idle (not the
-- gesture loop 80961) when the animation ends.
CUERVO_DRYLEAF_VANILLA_GestureLoopStart_Upper_onUpdate = GestureLoopStart_Upper_onUpdate
GestureLoopStart_Upper_onUpdate = function()
    if GetVariable("GestureID") == CUERVO_ULT_GESTURE then
        if CUERVO_ULT_ACTIVE == TRUE and CUERVO_ULT_FRAME < CUERVO_ULT_LOCK_FRAMES then
            return
        end
        if env(IsAnimEnd, 1) == TRUE then
            ExecEventAllBody("W_Idle")
            return
        end
    end
    return CUERVO_DRYLEAF_VANILLA_GestureLoopStart_Upper_onUpdate()
end

CUERVO_DRYLEAF_VANILLA_Update = Update
Update = function()
    if CUERVO_ULT_ACTIVE == TRUE then
        CUERVO_ULT_FRAME = CUERVO_ULT_FRAME + 1
        if CUERVO_ULT_FRAME >= CUERVO_ULT_LOCK_FRAMES then
            CUERVO_ULT_ACTIVE = FALSE -- cancels allowed; invincibility runs out with the SpEffect
        end
    end
    return CUERVO_DRYLEAF_VANILLA_Update()
end
