-- Cuervo character skill "Mist Raven" (docs/SKILLS_WEAPON_PLAN.md, stage 3, variant A).
-- Vanilla ExecAttack picks the skill event by env(GetHeroID), which does not
-- cover Cuervo, so ExecAttack is wrapped and the skill request is handled here
-- for characters with Cuervo's marker SpEffect.
--
-- Sequence: feather burst + short damage immunity (PassiveDodgeSpEffect, as the
-- double jump) -> face the locked-on target -> dash jump (W_Jump_D) with boosted
-- root motion, so Cuervo flies through/over the target -> after
-- CUERVO_RAVEN_ATTACK_FRAMES turn back to the target and play the heavy jump
-- attack (Hookclaws anims in a251, see hero.json animImport).
-- ponytail: no real teleport (HKS has no warp); a native warp is variant B.

-- Calibration knob: root-motion multiplier of the dash jump (vanilla ~1-1.4).
CUERVO_RAVEN_TRAVEL = 3
-- Calibration knob: frames from take-off to the turn + jump attack.
CUERVO_RAVEN_ATTACK_FRAMES = 18
CUERVO_RAVEN_ACTIVE = FALSE
CUERVO_RAVEN_FRAME = 0

function CuervoRavenJumpAttack()
    if GetVariable("IsLockon") == true then
        act(TurnToLockonTargetImmediately, 0)
    end
    SetVariable("JumpAttackForm", 2) -- heavy, as R2 in ExecFallAttack
    SetVariable("JumpAttackFormRequest", 1)
    if ContainDs3Dual(env(GetEquipWeaponSpecialCategoryNumber, HAND_RIGHT)) == TRUE then
        SetVariable("JumpAttack_HandCondition", 5)
    elseif c_Style == HAND_RIGHT_BOTH then
        SetVariable("JumpAttack_HandCondition", 1)
    else
        SetVariable("JumpAttack_HandCondition", 0)
    end
    SetVariable("JumpAttack_Land", 0)
    ExecEventAllBody("W_JumpAttack_Start_Falling")
end

CUERVO_MIST_RAVEN_VANILLA_ExecAttack = ExecAttack
ExecAttack = function(r1, r2, l1, l2, b1, b2, is_guard, blend_type, artsr1, artsr2, is_stealth_rolling)
    if env(1116, CUERVO_DOUBLE_JUMP_SPEFFECT) == TRUE and GetVariable("AddFookShotBlend") ~= 1
        and GetAttackRequest(is_guard) == ATTACK_REQUEST_SKILL then
        act(AddSpEffect, CUERVO_DOUBLE_JUMP_DODGE_SPEFFECT)
        if GetVariable("IsLockon") == true then
            act(TurnToLockonTargetImmediately, 0)
        end
        SetVariable("JumpDirection", 0)
        SetVariable("JumpAngle", 0)
        SetAIActionState()
        CUERVO_RAVEN_ACTIVE = TRUE
        CUERVO_RAVEN_FRAME = 0
        ExecEventAllBody("W_Jump_D")
        return TRUE
    end
    return CUERVO_MIST_RAVEN_VANILLA_ExecAttack(r1, r2, l1, l2, b1, b2, is_guard, blend_type, artsr1, artsr2, is_stealth_rolling)
end

-- Jump_D_onUpdate sets its own movement scale every frame; boost after it.
CUERVO_MIST_RAVEN_VANILLA_Jump_D_onUpdate = Jump_D_onUpdate
Jump_D_onUpdate = function()
    local r = CUERVO_MIST_RAVEN_VANILLA_Jump_D_onUpdate()
    if CUERVO_RAVEN_ACTIVE == TRUE then
        act(SetMovementScaleMult, CUERVO_RAVEN_TRAVEL)
    end
    return r
end

CUERVO_MIST_RAVEN_VANILLA_Update = Update
Update = function()
    if CUERVO_RAVEN_ACTIVE == TRUE then
        CUERVO_RAVEN_FRAME = CUERVO_RAVEN_FRAME + 1
        if CUERVO_RAVEN_FRAME == CUERVO_RAVEN_ATTACK_FRAMES then
            CUERVO_RAVEN_ACTIVE = FALSE
            if env(201) == FALSE then -- still airborne
                CuervoRavenJumpAttack()
            end
        end
    end
    return CUERVO_MIST_RAVEN_VANILLA_Update()
end
