-- Cuervo passive "Double Jump" (docs/SKILLS_WEAPON_PLAN.md, stage 1).
-- Appended to the vanilla c0000.hks by scripts/build-hks.ps1: the globals below
-- override the vanilla ones. Only characters with the marker SpEffect are affected.

-- NrHeroBuilder HeroIds.PassiveSpEffect for Cuervo (slot 11); the builder puts it
-- on Cuervo's helm as a resident SpEffect.
CUERVO_DOUBLE_JUMP_SPEFFECT = 710000
CUERVO_DOUBLE_JUMP_USED = FALSE

-- Second take-off in the air: the vanilla ground jump events (same animations,
-- height and landing as a normal jump). Candidates tried 2026-11-11:
-- W_WallJumpReady (higher, wall-kick pose), W_SuperJump (spiritstream launch,
-- far too high), W_Jump_FookShot (back flip, travels far).
function CuervoExecDoubleJump()
    if CUERVO_DOUBLE_JUMP_USED == TRUE or env(1116, CUERVO_DOUBLE_JUMP_SPEFFECT) == FALSE then
        return FALSE
    end
    if env(1106, ACTION_ARM_CHANGE_STYLE) == FALSE or GetVariable("JumpAttackForm") ~= 0 then
        return FALSE
    end
    if env(1001) <= 0 then -- no stamina, same rule as ExecJump
        return FALSE
    end
    CUERVO_DOUBLE_JUMP_USED = TRUE
    SetVariable("JumpAttackForm", 0)
    SetVariable("JumpUseMotion_Bool", false)
    SetVariable("JumpMotion_Override", 0.009999999776482582)
    SetVariable("JumpAttack_Land", 0)
    SetVariable("SwingPose", 0)
    act(2025, env(404))
    SetAIActionState()
    if GetVariable("MoveSpeedLevel") >= 0.6000000238418579 then
        SetVariable("JumpDirection", 0)
        SetVariable("JumpAngle", 0)
        SetVariable("IsEnableDirectionJumpTAE", true)
        ExecEvent("W_Jump_F")
    else
        SetVariable("JumpReachSelector", 0)
        ExecEvent("W_Jump_N")
    end
    return TRUE
end

-- Jump states (JumpCommonFunction, Jump_Loop, SuperJumpLoop) already ask
-- ExecWallJump for a second jump in the air; extend it.
CUERVO_VANILLA_ExecWallJump = ExecWallJump
ExecWallJump = function()
    if CUERVO_VANILLA_ExecWallJump() == TRUE then
        return TRUE
    end
    return CuervoExecDoubleJump()
end

-- Re-arm on the ground, like ISENABLE_WALLJUMP in the vanilla Update().
CUERVO_VANILLA_Update = Update
Update = function()
    if CUERVO_DOUBLE_JUMP_USED == TRUE and env(201) == TRUE then
        CUERVO_DOUBLE_JUMP_USED = FALSE
    end
    return CUERVO_VANILLA_Update()
end
