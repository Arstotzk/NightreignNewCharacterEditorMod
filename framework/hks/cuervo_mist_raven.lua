-- Cuervo character skill "Mist Raven" (docs/SKILLS_WEAPON_PLAN.md, stage 3.2).
-- Vanilla ExecAttack picks the skill event by env(GetHeroID) (Guardian:
-- W_WindAttackStart), which does not cover Cuervo, so ExecAttack is wrapped and
-- the skill request is handled here for characters with Cuervo's marker.
-- It plays the weapon-art one-shot state. Sword-art animations come from
-- a(600 + swordArtsType) of the weapon's art: Blind Spot (276) -> a876, which only
-- has the step anims 40080-40088. hero.json animImport copies Raptor of the Mists
-- (a757 40000/40005 crouch, 40010/40015 rise) into a876, so W_SwordArtsOneShot is
-- Raptor and L2 (W_SwordArtsRolling) stays Blind Spot. The rise on hit is vanilla:
-- the crouch puts SpEffect 100500, ExecDamage then fires W_SwordArtsStandDodge.

-- Diagnostic (owner test 2026-11-13: skill did nothing): feather burst on the
-- skill press shows the request reached this code. FALSE once the skill works.
CUERVO_MIST_RAVEN_DEBUG_FX = TRUE

CUERVO_MIST_RAVEN_VANILLA_ExecAttack = ExecAttack
ExecAttack = function(r1, r2, l1, l2, b1, b2, is_guard, blend_type, artsr1, artsr2, is_stealth_rolling)
    if env(1116, CUERVO_DOUBLE_JUMP_SPEFFECT) == TRUE and GetVariable("AddFookShotBlend") ~= 1
        and GetAttackRequest(is_guard) == ATTACK_REQUEST_SKILL then
        if CUERVO_MIST_RAVEN_DEBUG_FX == TRUE then
            act(AddSpEffect, CUERVO_DOUBLE_JUMP_DODGE_SPEFFECT)
        end
        SetVariable("SwordArtsOneShotCategory", 0)
        SetVariable("SwordArtsOneShotComboCategory", 0)
        ExecEventAllBody("W_SwordArtsOneShot")
        return TRUE
    end
    return CUERVO_MIST_RAVEN_VANILLA_ExecAttack(r1, r2, l1, l2, b1, b2, is_guard, blend_type, artsr1, artsr2, is_stealth_rolling)
end
