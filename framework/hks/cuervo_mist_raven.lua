-- Cuervo character skill "Mist Raven" (docs/SKILLS_WEAPON_PLAN.md, stage 3.2).
-- Cuervo is a Guardian clone, so the skill button fires Guardian's
-- W_WindAttackStart (ExecAttack, ATTACK_REQUEST_SKILL, HERO_TANK). For Cuervo it
-- plays the weapon-art one-shot state instead. Sword-art animations come from
-- a(600 + swordArtsType) of the weapon's art: Blind Spot (276) -> a876, which only
-- has the step anims 40080-40088. hero.json animImport copies Raptor of the Mists
-- (a757 40000/40005 crouch, 40010/40015 rise) into a876, so W_SwordArtsOneShot is
-- Raptor and L2 (W_SwordArtsRolling) stays Blind Spot. The rise on hit is vanilla:
-- the crouch puts SpEffect 100500, ExecDamage then fires W_SwordArtsStandDodge.
-- Appended after cuervo_double_jump.lua, so it wraps that file's ExecEventAllBody.

CUERVO_MIST_RAVEN_VANILLA_ExecEventAllBody = ExecEventAllBody
ExecEventAllBody = function(event)
    if event == "W_WindAttackStart" and env(1116, CUERVO_DOUBLE_JUMP_SPEFFECT) == TRUE then
        SetVariable("SwordArtsOneShotCategory", 0)
        SetVariable("SwordArtsOneShotComboCategory", 0)
        return CUERVO_MIST_RAVEN_VANILLA_ExecEventAllBody("W_SwordArtsOneShot")
    end
    return CUERVO_MIST_RAVEN_VANILLA_ExecEventAllBody(event)
end
