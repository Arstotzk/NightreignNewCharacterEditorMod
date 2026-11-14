-- Cuervo ultimate "Dryleaf Whirlwind" (ER DLC skill 2000, hkx a858_040000 from
-- MoreWeapons). Vanilla ExecAttack does not know Cuervo, so the ultimate
-- request is handled here, like the character skill in cuervo_mist_raven.lua.
--
-- The animation is played as gesture 96: the behavior graph has a clip for
-- a000_080960, but NR has no GestureParam row 96, so no player can use it.
-- heroes/cuervo/hero.json animImport copies a858 40000 into a00 80960 with:
-- - judges 2130-2133 -> 3974-3977 (NR: judge 3xxx -> BehaviorParam_PC
--   300000000 + judge % 1000, rows 300000974-977: Cirque hits with high
--   stance damage, as Blind Spot; hero ability rows 6xxx/7xxx gave no hits);
-- - events 1000 (spend 100% of the ultimate gauge) + 1002, as vanilla ultimates.
-- SpEffect CUERVO_ULT_ACTIVE_SPEFFECT: hero_select.dll keeps Cuervo invincible.

CUERVO_ULT_ACTIVE_SPEFFECT = 710005
CUERVO_ULT_GESTURE = 96
-- Calibration knob (frames at 60 fps, 120 = 2.0 s): no input cancels until after the
-- landing (crash hit 1.533-1.667 s, landing effects to 1.767 s); then the
-- ultimate ends in idle. Letting the gesture run on split the body: the vanilla
-- gesture update started the legs running while the upper body still played
-- the ultimate with turning locked.
-- ponytail: frame count, not seconds; below 60 fps the lock gets longer.
CUERVO_ULT_LOCK_FRAMES = 120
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

-- Gesture 96 is only ever ours: no vanilla gesture logic (cancels, legs
-- moving on their own) while it plays.
CUERVO_DRYLEAF_VANILLA_GestureLoopStart_Upper_onUpdate = GestureLoopStart_Upper_onUpdate
GestureLoopStart_Upper_onUpdate = function()
    if GetVariable("GestureID") == CUERVO_ULT_GESTURE then
        if CUERVO_ULT_ACTIVE == FALSE then
            ExecEventAllBody("W_Idle") -- left over after a load or a missed end
        end
        return
    end
    return CUERVO_DRYLEAF_VANILLA_GestureLoopStart_Upper_onUpdate()
end

CUERVO_DRYLEAF_VANILLA_Update = Update
Update = function()
    if CUERVO_ULT_ACTIVE == TRUE then
        CUERVO_ULT_FRAME = CUERVO_ULT_FRAME + 1
        if CUERVO_ULT_FRAME >= CUERVO_ULT_LOCK_FRAMES then
            CUERVO_ULT_ACTIVE = FALSE
            act(ClearSpEffect, CUERVO_ULT_ACTIVE_SPEFFECT)
            SetVariable("GestureID", 0)
            ExecEventAllBody("W_Idle") -- full control back, whole body
        end
    end
    return CUERVO_DRYLEAF_VANILLA_Update()
end
