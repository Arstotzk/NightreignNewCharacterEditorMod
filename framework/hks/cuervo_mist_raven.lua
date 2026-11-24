-- Cuervo character skill "Mist Raven" (docs/SKILLS_WEAPON_PLAN.md, stage 3).
-- Vanilla ExecAttack picks the skill event by env(GetHeroID), which does not
-- cover Cuervo, so ExecAttack is wrapped and the skill request is handled here
-- for characters with Cuervo's marker SpEffect.
--
-- Sequence:
-- 1. Gesture "Plea" (GestureParam 100, goods 9041; looped a000 81000/81001)
--    + dodge SpEffect (feathers, no damage, 0.6 s).
-- 2. No lock-on: back to idle after CUERVO_RAVEN_DODGE_ONLY_FRAMES (dodge only).
--    Locked on: after CUERVO_RAVEN_CROUCH_FRAMES warp marker SpEffect
--    + neutral jump. hero_select.dll (src/NrHeroSelectPlugin/src/warp.rs)
--    sees the marker and moves Cuervo behind and above the target.
-- 3. After CUERVO_RAVEN_ATTACK_FRAMES more: x1.6 attack power SpEffect, turn to
--    the target, heavy jump attack (Hookclaws anims in a251).

-- Marker + 1/2/3, see HeroBuildPipeline.ApplyPassiveMarker.
CUERVO_RAVEN_WARP_SPEFFECT = 710002
CUERVO_RAVEN_STRIKE_SPEFFECT = 710003
-- Skill in progress: hero_select.dll spends the charge and makes Cuervo invincible.
CUERVO_RAVEN_ACTIVE_SPEFFECT = 710004
CUERVO_RAVEN_GESTURE = 100
-- Relic 'skill hits lower defense and slow': passive marker 710020; the
-- follow-up jump attack applies 710021. 710021 has atkOccurrenceSpEffectId =
-- 710022, so only hits during this short window apply the debuff.
CUERVO_RELIC_SKILL_DEBUFF_MARKER = 710020
CUERVO_RELIC_SKILL_DEBUFF_BUFF = 710021
-- Calibration knobs (frames; HKS Update runs once per frame at 60 fps):
-- crouch length, then take-off -> jump attack.
-- ponytail: frame counts, not seconds; below 60 fps the crouch gets longer.
CUERVO_RAVEN_CROUCH_FRAMES = 36
CUERVO_RAVEN_DODGE_ONLY_FRAMES = 48
CUERVO_RAVEN_ATTACK_FRAMES = 8
CUERVO_RAVEN_ACTIVE = FALSE
CUERVO_RAVEN_FRAME = 0
CUERVO_RAVEN_WARPING = FALSE

-- Native skill-power effects match 111/112 (including Dryleaf Whirlwind).
-- Mist Raven's follow-up uses the shared 102 jump hit instead. Mirror the
-- active sources only for that plunge, without editing its shared attacks.
local raven_skill_bonus_first = 710044
local raven_skill_bonus_last = 710048

local function RavenHasSkillBonus(id)
    return env(GetSpEffectID, id) == TRUE or env(1116, id) == TRUE
end

local function RavenClearSkillBonuses()
    for id = raven_skill_bonus_first, raven_skill_bonus_last do
        act(ClearSpEffect, id)
    end
end

local function RavenApplySkillBonuses()
    RavenClearSkillBonuses()
    if RavenHasSkillBonus(7006700) then -- relic, including Will of the Balancers
        act(AddSpEffect, 710044)
    end
    if RavenHasSkillBonus(312300) then -- talisman
        act(AddSpEffect, 710045)
    end
    for tier = 2, 0, -1 do
        if RavenHasSkillBonus(8350000 + tier) then
            act(AddSpEffect, 710046 + tier)
            break -- one tier of the same weapon passive
        end
    end
end

function CuervoRavenJumpAttack()
    act(AddSpEffect, CUERVO_RAVEN_STRIKE_SPEFFECT)
    RavenApplySkillBonuses()
    if (env(1116, CUERVO_RELIC_SKILL_DEBUFF_MARKER) == TRUE or env(GetSpEffectID, CUERVO_RELIC_SKILL_DEBUFF_MARKER) == TRUE) then
        act(AddSpEffect, CUERVO_RELIC_SKILL_DEBUFF_BUFF)
    end
    if GetVariable("IsLockon") == true then
        act(TurnToLockonTargetImmediately, 0)
    end
    local hand = HAND_RIGHT
    if c_Style == HAND_LEFT_BOTH then
        hand = HAND_LEFT
    end
    local pairedMoveset = ContainDs3Dual(env(GetEquipWeaponSpecialCategoryNumber, hand)) == TRUE
    if IsEnableDualWielding() == HAND_RIGHT then
        -- Same form as a vanilla jumping L1 with two compatible weapons.
        SetVariable("JumpAttackForm", pairedMoveset and 6 or 3)
        SetVariable("JumpAttackFormRequest", pairedMoveset and 3 or 2)
    else
        SetVariable("JumpAttackForm", 2) -- heavy, as R2 in ExecFallAttack
        SetVariable("JumpAttackFormRequest", 1)
    end
    if pairedMoveset then
        SetVariable("JumpAttack_HandCondition", 5)
    elseif c_Style == HAND_LEFT_BOTH and GetEquipType(hand, WEAPON_CATEGORY_CROSSBOW) == TRUE then
        SetVariable("JumpAttack_HandCondition", 3)
    elseif c_Style == HAND_RIGHT_BOTH or c_Style == HAND_LEFT_BOTH then
        SetVariable("JumpAttack_HandCondition", 1)
    else
        SetVariable("JumpAttack_HandCondition", 0)
    end
    SetVariable("JumpAttack_Land", 0)
    ExecEventAllBody("W_JumpAttack_Start_Falling")
end

function CuervoRavenWarp()
    act(AddSpEffect, CUERVO_RAVEN_WARP_SPEFFECT)
    if GetVariable("IsLockon") == true then
        act(TurnToLockonTargetImmediately, 0)
    end
    SetVariable("JumpDirection", 0)
    SetVariable("JumpAngle", 0)
    ExecEventAllBody("W_Jump_N")
end

-- The follow-up uses the ordinary heavy jump moveset. If it missed, do not let
-- a new manual jump inherit its short debuff window. The skill's own takeoff
-- uses W_Jump_N directly, not ExecJump.
CUERVO_RAVEN_VANILLA_ExecJump = ExecJump
ExecJump = function()
    local jumped = CUERVO_RAVEN_VANILLA_ExecJump()
    if jumped == TRUE and env(1116, CUERVO_DOUBLE_JUMP_SPEFFECT) == TRUE then
        RavenClearSkillBonuses()
        if env(GetSpEffectID, CUERVO_RELIC_SKILL_DEBUFF_BUFF) == TRUE then
            act(ClearSpEffect, CUERVO_RELIC_SKILL_DEBUFF_BUFF)
        end
    end
    return jumped
end

CUERVO_MIST_RAVEN_VANILLA_ExecAttack = ExecAttack
ExecAttack = function(r1, r2, l1, l2, b1, b2, is_guard, blend_type, artsr1, artsr2, is_stealth_rolling)
    if env(1116, CUERVO_DOUBLE_JUMP_SPEFFECT) == TRUE and GetVariable("AddFookShotBlend") ~= 1
        and CUERVO_RAVEN_ACTIVE == FALSE
        and GetAttackRequest(is_guard) == ATTACK_REQUEST_SKILL then
        act(AddSpEffect, 710001)
        act(AddSpEffect, CUERVO_RAVEN_ACTIVE_SPEFFECT)
        if GetVariable("IsLockon") == true then
            act(TurnToLockonTargetImmediately, 0)
        end
        SetAIActionState()
        SetVariable("GestureID", CUERVO_RAVEN_GESTURE)
        ExecEventHalfBlend(Event_GestureLoopStart, ALLBODY)
        CUERVO_RAVEN_ACTIVE = TRUE
        CUERVO_RAVEN_FRAME = 0
        CUERVO_RAVEN_WARPING = FALSE
        return TRUE
    end
    return CUERVO_MIST_RAVEN_VANILLA_ExecAttack(r1, r2, l1, l2, b1, b2, is_guard, blend_type, artsr1, artsr2, is_stealth_rolling)
end

-- Successful dodge: a hit landing during the crouch, while the dodge SpEffect
-- (all damage cut to 0) is on. hero_select.dll keeps the invincible flag off
-- for that window so the hit reaches ExecDamage (as Raptor of the Mists does
-- with SpEffect 100500 in the vanilla ExecDamage). The hit causes no reaction;
-- with the [Cuervo] relic worn (marker SpEffect) it grants the attack buff.
CUERVO_RELIC_DODGE_MARKER = 710010
CUERVO_RELIC_DODGE_BUFF = 710011

CUERVO_MIST_RAVEN_VANILLA_ExecDamage = ExecDamage
ExecDamage = function(is_parry, is_attackwhileguard)
    if CUERVO_RAVEN_ACTIVE == TRUE and CUERVO_RAVEN_WARPING == FALSE
        and env(GetSpEffectID, 710001) == TRUE
        and (env(GetDamageLevel) > DAMAGE_LEVEL_NONE or env(HasReceivedAnyDamage) == TRUE
            or (env(GetReceivedDamageType) ~= DAMAGE_TYPE_INVALID
                and env(GetReceivedDamageType) ~= DAMAGE_TYPE_WEAK_POINT)) then
        if env(GetSpEffectID, CUERVO_RELIC_DODGE_MARKER) == TRUE then
            act(AddSpEffect, CUERVO_RELIC_DODGE_BUFF)
        end
        ResetDamageCount()
        return TRUE
    end
    return CUERVO_MIST_RAVEN_VANILLA_ExecDamage(is_parry, is_attackwhileguard)
end

CUERVO_MIST_RAVEN_VANILLA_Update = Update
Update = function()
    if CUERVO_RAVEN_ACTIVE == TRUE then
        CUERVO_RAVEN_FRAME = CUERVO_RAVEN_FRAME + 1
        if CUERVO_RAVEN_WARPING == FALSE then
            if CUERVO_RAVEN_FRAME == CUERVO_RAVEN_CROUCH_FRAMES and GetVariable("IsLockon") == true then
                CUERVO_RAVEN_WARPING = TRUE
                CuervoRavenWarp()
            elseif CUERVO_RAVEN_FRAME == CUERVO_RAVEN_DODGE_ONLY_FRAMES then
                CUERVO_RAVEN_ACTIVE = FALSE -- no target: dodge only
                act(ClearSpEffect, CUERVO_RAVEN_ACTIVE_SPEFFECT)
                ExecEventAllBody("W_Idle")
            end
        elseif CUERVO_RAVEN_FRAME == CUERVO_RAVEN_CROUCH_FRAMES + CUERVO_RAVEN_ATTACK_FRAMES then
            CUERVO_RAVEN_ACTIVE = FALSE
            act(AddSpEffect, 710042) -- arrival feathers after the native warp, even if already grounded
            if env(201) == FALSE then -- still airborne
                CuervoRavenJumpAttack()
            end
        end
    end
    return CUERVO_MIST_RAVEN_VANILLA_Update()
end
