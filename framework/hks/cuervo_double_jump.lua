-- Cuervo passive "Double Jump" (docs/SKILLS_WEAPON_PLAN.md, stage 1).
-- Appended to the vanilla c0000.hks by scripts/build-hks.ps1: the globals below
-- override the vanilla ones. Only characters with the marker SpEffect are affected.

-- NrHeroBuilder HeroIds.PassiveSpEffect for Cuervo (slot 11); the builder puts it
-- on Cuervo's helm as a resident SpEffect.
CUERVO_DOUBLE_JUMP_SPEFFECT = 710000
-- Second takeoff: one second of protection + feather burst
-- (Raptor of the Mists protection 1570 + FFX 440705), applied on take-off.
local CUERVO_DOUBLE_JUMP_DODGE_SPEFFECT = 710049
CUERVO_DOUBLE_JUMP_USED = FALSE
-- TRUE from our take-off until landing / the next vanilla wall jump.
CUERVO_DOUBLE_JUMP_ACTIVE = FALSE
local cuervoDuskbloodsAirJumpActive = false
local cuervoDuskbloodsForwardAngle = nil
local cuervoPreviousWallJumpType = nil
local cuervoJumpArmed = false
local cuervoJumpAirborne = false
local cuervoAirDashUsed = false
local cuervoDashPreviousSelector = nil
local cuervoDashInput = nil
local cuervoDashFollowInput = false
local cuervoDashElapsed = nil
local cuervoDashInLate = false
local cuervoDashExiting = false
local cuervoTryingVanillaWallJump = false
local cuervoWallReady = false
local cuervoWallJumpTaken = false
local cuervoWallKickSelector = nil
local cuervoWallKickElapsed = nil
local cuervoWallFollowupEnding = false
local cuervoHoldWallPose = false
local cuervoFollowupSlot = nil
local cuervoFollowupPreviousSelector = nil
local cuervoFollowupInLate = false
local cuervoLateActive = false
local cuervoChainLanding = nil
local cuervoChainJumpPending = false
local cuervoFallJumpPending = false
local cuervoJumpHeld = false
local cuervoJumpRequested = false
local cuervoEarlyDashJump = false
local CUERVO_DASH_DURATION = 0.55
local CUERVO_DASH_JUMP_CANCEL = 0.45
-- The behavior graph plays Cuervo's first wall pose in 21 frames at 30 fps.
local CUERVO_WALL_FIRST_SLOT = 32
local CUERVO_WALL_KICK_DURATION = 21 / 30
local CUERVO_WALL_FOLLOWUP_OPEN = CUERVO_WALL_KICK_DURATION - 3 / 30
local cuervoDodgeHeld = false
local cuervoDodgeQueued = false
local cuervoOwnsDodge = false
local cuervoGroundDodge = false
local cuervoDiscardDodge = false

local function CuervoFinishDirectedKick()
    if cuervoPreviousWallJumpType ~= nil and hkbGetVariable("Selector_WallJumpType") == 5 then
        SetVariable("Selector_WallJumpType", cuervoPreviousWallJumpType)
    end
    cuervoPreviousWallJumpType = nil
    cuervoDuskbloodsAirJumpActive = false
end

local function CuervoFinishAirDash()
    if cuervoDashFollowInput then
        act(LockonSystemUnableToTurnAngle, 0, 0)
    end
    if cuervoDashPreviousSelector ~= nil then
        local slot = hkbGetVariable("Selector_WallJumpType")
        if (slot >= 6 and slot <= 13) or (slot >= 24 and slot <= 31) then
            SetVariable("Selector_WallJumpType", cuervoDashPreviousSelector)
        end
        cuervoDashPreviousSelector = nil
    end
    cuervoDashElapsed = nil
    cuervoDashInLate = false
    cuervoDashExiting = false
    cuervoDashFollowInput = false
end

local function CuervoFinishFollowupJump()
    if cuervoFollowupSlot ~= nil and hkbGetVariable("Selector_WallJumpType") == cuervoFollowupSlot then
        SetVariable("Selector_WallJumpType", cuervoFollowupPreviousSelector)
    end
    cuervoFollowupSlot = nil
    cuervoFollowupPreviousSelector = nil
    cuervoFollowupInLate = false
end

local function CuervoRestoreWallKickSelector()
    if cuervoWallKickSelector ~= nil then
        local slot = hkbGetVariable("Selector_WallJumpType")
        if (slot >= 14 and slot <= 18)
            or (slot >= CUERVO_WALL_FIRST_SLOT and slot < CUERVO_WALL_FIRST_SLOT + 5) then
            SetVariable("Selector_WallJumpType", cuervoWallKickSelector)
        end
    end
    cuervoWallKickSelector = nil
end

local function CuervoDodgeRequested()
    return env(ActionRequest, ACTION_ARM_ROLLING) == TRUE
        or env(ActionRequest, ACTION_ARM_BACKSTEP) == TRUE
end

local function CuervoDodgeHeld()
    -- SP_MOVE is the mapped sprint/dodge button. ROLLING and BACKSTEP are
    -- queued actions generated from it; neither reports the held button.
    return env(ActionDuration, ACTION_ARM_SP_MOVE) > 0
end

local function CuervoIsNormalFall()
    return IsNodeActive("FallStart_CMSG", "FallLoop_CMSG") == TRUE
end

local function CuervoSampleChainJump(grounded)
    cuervoFallJumpPending = false
    if CUERVO_DUSKBLOODS_AIRJUMP ~= true or env(GetSpEffectID, CUERVO_DOUBLE_JUMP_SPEFFECT) ~= TRUE then
        return
    end
    local held = env(ActionDuration, ACTION_ARM_JUMP) > 0
    local requested = env(ActionRequest, ACTION_ARM_JUMP) == TRUE
    local pressed = held and not cuervoJumpHeld
    local queued = requested and not cuervoJumpRequested and not held and not cuervoJumpHeld
    cuervoJumpHeld = held
    cuervoJumpRequested = requested
    if grounded == TRUE then
        cuervoChainJumpPending = false
    elseif CUERVO_DOUBLE_JUMP_USED == FALSE and (pressed or queued) then
        if cuervoDashElapsed ~= nil then
            if cuervoDashElapsed + GetDeltaTime() + 1e-6 < CUERVO_DASH_JUMP_CANCEL then
                cuervoEarlyDashJump = true
            elseif pressed or not cuervoEarlyDashJump then
                cuervoChainJumpPending = true
            end
        elseif cuervoWallKickElapsed ~= nil or cuervoWallReady then
            cuervoChainJumpPending = true
        elseif CuervoIsNormalFall() then
            cuervoFallJumpPending = true
        end
    end
end

local function CuervoSampleAirDashInput(grounded)
    if CUERVO_DUSKBLOODS_AIRJUMP ~= true or env(GetSpEffectID, CUERVO_DOUBLE_JUMP_SPEFFECT) ~= TRUE then
        cuervoDodgeHeld = false
        cuervoDodgeQueued = false
        cuervoOwnsDodge = false
        cuervoGroundDodge = false
        cuervoDiscardDodge = false
        return
    end
    local airborne = grounded == FALSE and (cuervoJumpArmed or CUERVO_DOUBLE_JUMP_USED == TRUE
        or CuervoIsNormalFall())
    local held = CuervoDodgeHeld()
    local queued = CuervoDodgeRequested()
    local pressed = held and not cuervoDodgeHeld
    local newRequest = queued and not cuervoDodgeQueued
    cuervoDodgeHeld = held
    cuervoDodgeQueued = queued
    if pressed then
        cuervoOwnsDodge = airborne
        cuervoGroundDodge = not airborne
    elseif not held and not queued and grounded == TRUE and not cuervoJumpAirborne then
        cuervoOwnsDodge = false
        cuervoGroundDodge = false
    end
    if pressed or not queued then
        cuervoDiscardDodge = false
    end
    if airborne and (pressed or newRequest) then
        cuervoOwnsDodge = true
        if not cuervoAirDashUsed and cuervoDashInput == nil then
            local angle = 180 -- Dodge without movement follows the backstep direction.
            local moving = hkbGetVariable("MoveSpeedLevel") > 0
            -- The directed double jump already turned the body off the target.
            -- TurnAngle measures the remaining turn to the stick from that heading.
            cuervoDashFollowInput = moving and CUERVO_DOUBLE_JUMP_USED == TRUE
            if moving then
                local locked = GetVariable("IsLockon") == true
                angle = hkbGetVariable(locked and not cuervoDashFollowInput and "MoveAngle" or "TurnAngle")
            end
            cuervoDashInput = angle
            act(AddSpEffect, 710094)
        end
    end
    if queued and (airborne or cuervoOwnsDodge or cuervoDiscardDodge or (cuervoJumpAirborne and not cuervoGroundDodge)) then
        cuervoDiscardDodge = true
        ResetRequest()
        if not held then
            cuervoOwnsDodge = false
        end
        return true
    end
end

local function CuervoHoldDashHeading()
    act(LockonSystemUnableToTurnAngle, 180, 180)
    act(LockonFixedAngleCancel)
    act(DisallowAdditiveTurning, TRUE)
end

local function CuervoStartAirDash()
    CuervoFinishDirectedKick()
    CUERVO_DOUBLE_JUMP_ACTIVE = FALSE
    cuervoDashPreviousSelector = cuervoFollowupPreviousSelector or cuervoWallKickSelector
        or hkbGetVariable("Selector_WallJumpType")
    cuervoDashInLate = CUERVO_IN_WALL_START == TRUE and not cuervoLateActive
    local baseSlot = cuervoDashInLate and 24 or 6
    cuervoChainJumpPending = false
    cuervoWallKickElapsed = nil
    cuervoEarlyDashJump = false
    if cuervoDashFollowInput then
        SetVariable("Selector_WallJumpType", baseSlot)
        CuervoHoldDashHeading()
        act(FaceDirection, cuervoDashInput)
    elseif GetVariable("IsLockon") == true then
        local sector = math.floor((cuervoDashInput + 22.5) / 45) % 8
        SetVariable("Selector_WallJumpType", baseSlot + sector)
        if sector == 0 or sector == 4 then
            act(TurnToLockonTargetImmediately)
        else
            -- Same order as the directed double jump in WallJumpReady.
            act(LockonFixedAngleCancel)
            act(FaceDirection, cuervoDashInput)
        end
    else
        SetVariable("Selector_WallJumpType", baseSlot)
        act(FaceDirection, cuervoDashInput)
    end
    cuervoDashInput = nil
    cuervoJumpArmed = true
    cuervoAirDashUsed = true
    cuervoChainLanding = true
    AddStamina(STAMINA_REDUCE_ROLLING)
    act(AddSpEffect, 710095)
    SetAIActionState()
    ExecEventAllBody(cuervoDashInLate and "W_WallJumpCancelLate" or "W_WallJumpStart")
end
-- TRUE while the vanilla WallJumpReady_onUpdate runs (see below).
CUERVO_IN_VANILLA_WALL_READY = FALSE
-- Calibration knob: root-motion travel multiplier (act 2001) for the kick while
-- the stick is held. Vanilla wall jump uses 1..1.4. Raise for more carry.
CUERVO_DOUBLE_JUMP_TRAVEL = 2
-- Calibration knob: frames into a wall kick after which Cuervo drops to
-- Jump_Loop while another kick is still available. The kick animation accepts
-- the jump button only near its end (owner, 2026-11-12: the next kick worked
-- just before landing). Lower = earlier next kick, but cuts the kick's rise.
-- 0 = off (vanilla length).
CUERVO_WALL_KICK_CANCEL_FRAMES = 25
CUERVO_WALL_KICK_FRAME = 0
-- "super": W_SuperJump (spiritstream launch) - normal jump motion, keeps the
-- run, height from CUERVO_DOUBLE_JUMP_HEIGHT. "wall": wall-kick (above).
CUERVO_DOUBLE_JUMP_MODE = "wall"
-- Calibration knob for "super": vanilla passes env(366)/100 here (3000..7500 ->
-- 30..75 for spiritstreams). Lower = lower jump.
CUERVO_DOUBLE_JUMP_HEIGHT = 1
-- "wall" variant knobs (behavior WallJumpStart_<wall>_<input>_CMSG).
-- Contact = imaginary wall side: 0 front, 1 back, 2/3 sides.
-- Type = input: 0 none, 1 forward, 2 back, 3/4 sides.
-- FLIP = turn the back to the stick first (works with contact 0 + type 2, but
-- the turn is visible). Without FLIP the character keeps facing the stick.
CUERVO_DOUBLE_JUMP_WALL_CONTACT = 1
CUERVO_DOUBLE_JUMP_WALL_TYPE = 1
CUERVO_DOUBLE_JUMP_FLIP = FALSE

-- The wall-kick leap always carries the character away from the imaginary
-- wall, so pick the wall opposite the direction the stick points. Standing
-- still keeps the vanilla "straight up" kick (MoveSpeedLevel 0 -> the ready
-- state picks WallJumpType 0). Travel direction per contact type was measured
-- in the training arena 2026-11-12: 0 = forward, 1 = back, 2/3 = sides.
function CuervoDoubleJumpContactType()
    if hkbGetVariable("MoveSpeedLevel") == 0 then
        return 1
    end
    local angle = hkbGetVariable("TurnAngle")
    if angle > -45 and angle < 45 then
        return 0
    elseif angle > 135 or angle < -135 then
        return 1
    elseif angle > -135 and angle < -45 then
        return 2
    end
    return 3
end

local function CuervoStartFollowupJump(from_fall)
    cuervoFollowupPreviousSelector = cuervoDashPreviousSelector or cuervoWallKickSelector
        or hkbGetVariable("Selector_WallJumpType")
    cuervoFollowupInLate = not from_fall and not cuervoLateActive
    if cuervoDuskbloodsForwardAngle ~= nil then
        cuervoFollowupSlot = cuervoFollowupInLate and 21 or 5
        if GetVariable("IsLockon") == true then act(LockonFixedAngleCancel) end
        act(FaceDirection, cuervoDuskbloodsForwardAngle)
        act(SetMovementScaleMult, CUERVO_DOUBLE_JUMP_TRAVEL)
    else
        local stationary = cuervoFollowupInLate and 22 or 19
        cuervoFollowupSlot = stationary + (cuervoWallJumpTaken and 1 or 0)
    end
    SetVariable("Selector_WallJumpType", cuervoFollowupSlot)
    cuervoWallKickElapsed = nil
    act(AddSpEffect, 710090)
    ExecEventAllBody(cuervoFollowupInLate and "W_WallJumpCancelLate" or "W_WallJumpStart")
end

-- Second take-off in the air: the vanilla wall-jump kick (W_WallJumpReady ->
-- W_WallJumpStart), without a wall. Higher than a normal jump; the stick picks
-- the direction (WallJumpReady_onUpdate). Chosen by the owner 2026-11-11 over
-- W_Jump_N/F (normal height), W_SuperJump (spiritstream launch, far too high)
-- and W_Jump_FookShot (back flip, travels far).
function CuervoExecDoubleJump(buffered, from_fall)
    if CUERVO_IN_VANILLA_WALL_READY == TRUE then
        return FALSE
    end
    if CUERVO_DOUBLE_JUMP_USED == TRUE or env(1116, CUERVO_DOUBLE_JUMP_SPEFFECT) == FALSE then
        return FALSE
    end
    if CUERVO_DUSKBLOODS_AIRJUMP == true and env(201) == TRUE then
        return FALSE
    end
    if (not buffered and env(1106, ACTION_ARM_CHANGE_STYLE) == FALSE) or GetVariable("JumpAttackForm") ~= 0 then
        return FALSE
    end
    if env(1001) <= 0 then -- no stamina, same rule as ExecJump
        return FALSE
    end
    CUERVO_DOUBLE_JUMP_USED = TRUE
    CUERVO_DOUBLE_JUMP_ACTIVE = TRUE
    cuervoChainJumpPending = false
    cuervoDuskbloodsForwardAngle = nil
    if CUERVO_DUSKBLOODS_AIRJUMP == true and hkbGetVariable("MoveSpeedLevel") > 0 then
        cuervoDuskbloodsForwardAngle = hkbGetVariable(GetVariable("IsLockon") == true and "MoveAngle" or "TurnAngle")
    end
    act(1001, STAMINA_REDUCE_RIDE_JUMP) -- same cost as the vanilla wall jump
    if CUERVO_DUSKBLOODS_AIRJUMP ~= true or CUERVO_DOUBLE_JUMP_MODE == "super" then
        act(2002, CUERVO_DOUBLE_JUMP_DODGE_SPEFFECT)
    else
        cuervoChainLanding = true
        act(2002, 710093) -- accepted input, before the takeoff TAE
    end
    act(2025, env(404))
    SetAIActionState()
    if CUERVO_DOUBLE_JUMP_MODE == "super" then
        CUERVO_DOUBLE_JUMP_ACTIVE = FALSE -- wall-kick overrides stay off
        SetVariable("JumpAttackForm", 0)
        SetVariable("JumpUseMotion_Bool", false)
        SetVariable("JumpMotion_Override", 0.009999999776482582)
        SetVariable("JumpAttack_Land", 0)
        SetVariable("SwingPose", 0)
        SetVariable("IsAttackWhileTorchGuard", CUERVO_DOUBLE_JUMP_HEIGHT)
        SetVariable("IndexSuperJump", 0)
        ExecEventAllBody("W_SuperJump")
        return TRUE
    end
    if CUERVO_DUSKBLOODS_AIRJUMP == true
        and (from_fall or CUERVO_IN_WALL_START == TRUE or cuervoAirDashUsed or cuervoWallJumpTaken) then
        CuervoStartFollowupJump(from_fall)
        return TRUE
    end
    SetVariable("Selector_WallContactType", CuervoDoubleJumpContactType())
    ExecEventAllBody("W_WallJumpReady")
    return TRUE
end

-- Jump states (JumpCommonFunction, Jump_Loop, SuperJumpLoop) already ask
-- ExecWallJump for a second jump in the air; extend it.
CUERVO_VANILLA_ExecWallJump = ExecWallJump
ExecWallJump = function()
    if cuervoWallKickElapsed ~= nil or cuervoDashElapsed ~= nil then
        return FALSE -- these states use their own cancel windows
    end
    cuervoTryingVanillaWallJump = true
    local result = CUERVO_VANILLA_ExecWallJump()
    cuervoTryingVanillaWallJump = false
    if result == TRUE then
        CUERVO_DOUBLE_JUMP_ACTIVE = FALSE
        return TRUE
    end
    return CuervoExecDoubleJump()
end

-- Re-arm on the ground, like ISENABLE_WALLJUMP in the vanilla Update().
CUERVO_VANILLA_Update = Update
Update = function()
    local grounded = env(201)
    if grounded == FALSE and cuervoChainLanding == false then
        cuervoChainLanding = nil
    end
    CuervoSampleChainJump(grounded)
    CuervoSampleAirDashInput(grounded)
    if cuervoWallKickElapsed ~= nil and grounded == FALSE then
        cuervoWallKickElapsed = cuervoWallKickElapsed + GetDeltaTime()
    end
    if grounded == TRUE and (cuervoJumpAirborne or cuervoAirDashUsed) then
        cuervoJumpArmed = false
        cuervoJumpAirborne = false
        cuervoAirDashUsed = false
        cuervoDashInput = nil
        if cuervoDashPreviousSelector == nil then cuervoDashFollowInput = false end
    elseif grounded == FALSE and (cuervoJumpArmed or CUERVO_DOUBLE_JUMP_USED == TRUE) then
        cuervoJumpAirborne = true
    end
    if CUERVO_DOUBLE_JUMP_USED == TRUE and grounded == TRUE then
        CUERVO_DOUBLE_JUMP_USED = FALSE
        CUERVO_DOUBLE_JUMP_ACTIVE = FALSE
        CuervoFinishDirectedKick()
        cuervoDuskbloodsForwardAngle = nil
    end
    if CUERVO_PENDING_WALL_READY == TRUE and grounded == TRUE then
        CUERVO_PENDING_WALL_READY = FALSE
    end
    if grounded == TRUE then
        cuervoWallReady = false
        cuervoWallJumpTaken = false
        cuervoWallKickElapsed = nil
        cuervoWallFollowupEnding = false
        CuervoRestoreWallKickSelector()
    end
    local result = CUERVO_VANILLA_Update()
    -- Vanilla Update clears the lock-on turn restriction before state updates.
    if cuervoDashPreviousSelector ~= nil and cuervoDashFollowInput and not cuervoDashExiting
        and grounded == FALSE then
        CuervoHoldDashHeading()
    end
    return result
end

local CuervoVanillaExecEvent = ExecEvent
ExecEvent = function(event, ...)
    if CUERVO_DUSKBLOODS_AIRJUMP == true and
        (event == "W_Jump_N" or event == "W_Jump_F" or event == "W_Jump_D" or event == "W_Jump_S")
        and env(GetSpEffectID, CUERVO_DOUBLE_JUMP_SPEFFECT) == TRUE then
        cuervoJumpArmed = true
        cuervoChainLanding = nil
    end
    return CuervoVanillaExecEvent(event, ...)
end

local CuervoVanillaActJump = Act_Jump
local function CuervoTryAirDash()
    if cuervoDashInput == nil or cuervoAirDashUsed
        or CUERVO_PENDING_WALL_READY == TRUE or CUERVO_IN_VANILLA_WALL_READY == TRUE
        or (cuervoFollowupInLate and CUERVO_IN_WALL_START == TRUE)
        or env(201) ~= FALSE or GetVariable("JumpAttackForm") ~= 0
        or env(GetSpEffectID, CUERVO_DOUBLE_JUMP_SPEFFECT) ~= TRUE then
        return FALSE
    end
    if env(GetStamina) <= 0 then
        cuervoDashInput = nil
        return FALSE
    end
    CuervoStartAirDash()
    return TRUE
end

Act_Jump = function()
    local result = CuervoVanillaActJump()
    if result ~= TRUE and CuervoTryAirDash() == TRUE then
        return TRUE
    end
    return result
end

-- Stepping off a ledge uses the fall callbacks instead of Act_Jump.
local CuervoVanillaFallCommonFunction = FallCommonFunction
FallCommonFunction = function(enable_falling_death, is_jump, fall_style)
    local result = CuervoVanillaFallCommonFunction(enable_falling_death, is_jump, fall_style)
    if result == TRUE or CUERVO_DUSKBLOODS_AIRJUMP ~= true or fall_style ~= FALL_DEFAULT
        or env(IsLanding) ~= FALSE or env(IsTruelyLanding) == TRUE
        or env(GetSpEffectID, CUERVO_DOUBLE_JUMP_SPEFFECT) ~= TRUE then
        return result
    end
    -- Ordinary falls may not queue ACTION_ARM_JUMP. Read the captured press
    -- and enter the takeoff directly, without the wall-ready state.
    local jump = cuervoFallJumpPending or env(ActionRequest, ACTION_ARM_JUMP) == TRUE
    cuervoFallJumpPending = false
    if CuervoTryAirDash() == TRUE or (jump and CuervoExecDoubleJump(true, true) == TRUE) then
        return TRUE
    end
    return result
end

local CuervoVanillaEvasionRequest = GetEvasionRequest
GetEvasionRequest = function()
    local request = CuervoVanillaEvasionRequest()
    if (request == ATTACK_REQUEST_ROLLING or request == ATTACK_REQUEST_BACKSTEP)
        and (cuervoOwnsDodge or cuervoJumpAirborne or cuervoDiscardDodge)
        and CuervoSampleAirDashInput(env(201)) then
        return ATTACK_REQUEST_INVALID
    end
    return request
end

-- Vanilla WallJumpReady_onUpdate re-picks Selector_WallContactType from
-- ContactWallAngle when the stick is held; in the open air that angle is stale.
-- The "kick back off the wall" variant (wall in front, input B) flies smoothly,
-- the "forward" one lurches (owner, 2026-11-12). So for our jump: turn the back
-- to the stick (act 2029, like the vanilla back jump in ExecJump) and play the
-- back kick - the character travels where the stick points.
CUERVO_VANILLA_WallJumpReady_onUpdate = WallJumpReady_onUpdate
WallJumpReady_onUpdate = function()
    if cuervoDashPreviousSelector ~= nil then return end
    if cuervoWallKickSelector ~= nil and cuervoWallJumpTaken then return end
    local moving = hkbGetVariable("MoveSpeedLevel") > 0
    local lockon = GetVariable("IsLockon") == true
    local capturedForward = cuervoDuskbloodsForwardAngle ~= nil
    if CUERVO_DUSKBLOODS_AIRJUMP == true and CUERVO_DOUBLE_JUMP_ACTIVE == TRUE then
        act(2002, 710092) -- test-only positive control: our ready handler ran
        if moving or capturedForward then
            if not cuervoDuskbloodsAirJumpActive then
                cuervoPreviousWallJumpType = hkbGetVariable("Selector_WallJumpType")
                act(2002, 710090)
            end
            cuervoDuskbloodsAirJumpActive = true
            if lockon then act(2018) end
            local angle = moving and hkbGetVariable(lockon and "MoveAngle" or "TurnAngle")
                or cuervoDuskbloodsForwardAngle
            act(2029, angle)
            SetAIActionState()
            -- Slot 5 bypasses both vanilla movement layers at state entry.
            SetVariable("Selector_WallJumpType", 5)
            act(2001, CUERVO_DOUBLE_JUMP_TRAVEL)
            ExecEventAllBody("W_WallJumpStart")
            return
        end
    end
    if CUERVO_DOUBLE_JUMP_ACTIVE == FALSE or not moving then
        -- The vanilla ready state calls JumpCommonFunction -> ExecWallJump right
        -- after its kick, while the wall-jump press is still buffered: that
        -- fired our double jump on the same press, so at a wall you got only
        -- two take-offs. Block it here; the next press gets the double jump.
        CUERVO_IN_VANILLA_WALL_READY = TRUE
        CUERVO_VANILLA_WallJumpReady_onUpdate()
        CUERVO_IN_VANILLA_WALL_READY = FALSE
        return
    end
    SetAIActionState()
    SetVariable("Selector_WallContactType", CUERVO_DOUBLE_JUMP_WALL_CONTACT)
    if lockon then
        -- Locked on, the engine keeps facing the target, so a turn does nothing.
        -- Pick the kick direction from MoveAngle like vanilla WallJumpReady does
        -- and cancel the fixed lock-on facing (act 2018).
        local a = GetVariable("MoveAngle")
        if a > -45 and a < 45 then
            SetVariable("Selector_WallJumpType", 1)
        elseif a >= 45 and a <= 135 then
            SetVariable("Selector_WallJumpType", 4)
        elseif a >= -135 and a <= -45 then
            SetVariable("Selector_WallJumpType", 3)
        else
            SetVariable("Selector_WallJumpType", 2)
        end
        act(2018)
    else
        local angle = hkbGetVariable("TurnAngle")
        if CUERVO_DOUBLE_JUMP_FLIP == TRUE then
            act(2029, angle - 180)
        else
            act(2029, angle)
        end
        SetVariable("Selector_WallJumpType", CUERVO_DOUBLE_JUMP_WALL_TYPE)
    end
    act(2001, CUERVO_DOUBLE_JUMP_TRAVEL)
    ExecEventAllBody("W_WallJumpStart")
end

-- The unlocked wall kick holds its launch heading through the vanilla update.
CUERVO_VANILLA_act = act
act = function(id, ...)
    if id == 2018 and CUERVO_DOUBLE_JUMP_ACTIVE == TRUE and GetVariable("IsLockon") ~= true then
        return
    end
    return CUERVO_VANILLA_act(id, ...)
end

-- WallJumpStart_onUpdate resets act(2001) to ~1 every frame; keep our boost.
CUERVO_VANILLA_WallJumpStart_onUpdate = WallJumpStart_onUpdate
local function CuervoLandChain()
    if cuervoChainLanding == nil or GetVariable("JumpAttackForm") ~= 0
        or (env(201) ~= TRUE and env(IsTruelyLanding) ~= TRUE) then
        return false
    end
    if cuervoChainLanding then
        cuervoChainLanding = false
        if CuervoVanillaActJump() == TRUE then return true end
        local height = env(GetFallHeight) / 100
        local landIndex = GetLandIndex(height, FALSE)
        SetVariable("LandIndex", landIndex)
        SetVariable("LandIndex2", GetLandIndex2(height, TRUE))
        local speed = GetVariable("MoveSpeedLevel")
        if SetSlowFeet() == TRUE then speed = 0 end
        if speed > 0.6 then
            if JUMPS == 1 then
                ExecEventNoReset("W_Jump_Land_To_Sprint")
            elseif landIndex == LAND_HEAVY then
                ExecEvasion(FALSE, ESTEP_LAND, FALSE)
            elseif speed > 1.1 then
                ExecEventNoReset("W_Jump_Land_To_Dash")
            else
                SetVariable("JumpLandMoveDirection", GetVariable("MoveDirection"))
                ExecEventNoReset("W_Jump_Land_To_Run")
            end
        else
            if landIndex > 0 then ResetRequest() end
            local event = JUMPF == 1 and "W_Jump_Land_F" or JUMPD == 1 and "W_Jump_Land_D"
                or JUMPS == 1 and "W_Jump_Land_S" or "W_Jump_Land_N"
            ExecEventNoReset(event)
        end
    end
    return true
end

local function CuervoUpdateAirDash()
    if CuervoLandChain() then return end
    if cuervoDashExiting or (cuervoFollowupSlot ~= nil and cuervoFollowupInLate ~= cuervoDashInLate) then
        return
    end
    local slot = hkbGetVariable("Selector_WallJumpType")
    local sector = slot - (cuervoDashInLate and 24 or 6)
    if cuervoDashFollowInput then
        CuervoHoldDashHeading()
    elseif GetVariable("IsLockon") == true and sector > 0 and sector < 8 and sector ~= 4 then
        act(LockonFixedAngleCancel)
    end
    act(DisallowAdditiveTurning, TRUE)
    if CuervoVanillaActJump() == TRUE then
        return
    end
    cuervoDashElapsed = cuervoDashElapsed + GetDeltaTime()
    if cuervoChainJumpPending and cuervoDashElapsed + 1e-6 >= CUERVO_DASH_JUMP_CANCEL then
        cuervoChainJumpPending = false
        if CuervoExecDoubleJump(true) == TRUE then return end
    end
    if cuervoDashElapsed >= CUERVO_DASH_DURATION then
        cuervoDashExiting = true
        ExecEventAllBody("W_Jump_Loop")
    end
end

local function CuervoUpdateFollowupJump()
    if CuervoLandChain() then return end
    if cuervoDashPreviousSelector ~= nil and cuervoDashInLate ~= cuervoFollowupInLate then return end
    local result = CUERVO_VANILLA_WallJumpStart_onUpdate()
    if cuervoFollowupSlot == 5 or cuervoFollowupSlot == 21 then
        act(SetMovementScaleMult, CUERVO_DOUBLE_JUMP_TRAVEL)
    end
    return result
end

local function CuervoTryWallFollowup()
    if cuervoWallKickElapsed == nil or not cuervoChainJumpPending
        or cuervoWallKickElapsed + 1e-6 < CUERVO_WALL_FOLLOWUP_OPEN or env(201) ~= FALSE then
        return false
    end
    cuervoChainJumpPending = false
    return CuervoExecDoubleJump(true) == TRUE
end

WallJumpStart_onUpdate = function()
    if cuervoDashElapsed ~= nil and not cuervoDashInLate then
        return CuervoUpdateAirDash()
    end
    if cuervoFollowupSlot ~= nil and not cuervoFollowupInLate then
        return CuervoUpdateFollowupJump()
    end
    if CuervoLandChain() then return end
    -- During the blend the outgoing state can still update. Its stock
    -- JumpCommonFunction can send W_Jump_Loop before the new clip reaches TAE.
    if cuervoDashInLate or cuervoFollowupInLate then return end
    if CuervoTryWallFollowup() then return end
    if cuervoWallKickElapsed ~= nil and cuervoWallKickElapsed + 1e-6 >= CUERVO_WALL_KICK_DURATION then
        if not cuervoWallFollowupEnding then
            cuervoWallFollowupEnding = true
            ExecEventAllBody("W_Jump_Loop")
        end
        return
    end
    CUERVO_WALL_KICK_FRAME = CUERVO_WALL_KICK_FRAME + 1
    if not cuervoDuskbloodsAirJumpActive and cuervoWallKickElapsed == nil
        and CUERVO_WALL_KICK_CANCEL_FRAMES > 0 and CUERVO_WALL_KICK_FRAME == CUERVO_WALL_KICK_CANCEL_FRAMES
        and CUERVO_PENDING_WALL_READY == FALSE
        and env(1116, CUERVO_DOUBLE_JUMP_SPEFFECT) == TRUE
        and (CUERVO_DOUBLE_JUMP_USED == FALSE or ISENABLE_WALLJUMP == TRUE) then
        ExecEventAllBody("W_Jump_Loop")
        return
    end
    cuervoHoldWallPose = cuervoWallKickElapsed ~= nil and cuervoWallKickElapsed < CUERVO_WALL_KICK_DURATION
    local r = CUERVO_VANILLA_WallJumpStart_onUpdate()
    cuervoHoldWallPose = false
    if cuervoDuskbloodsAirJumpActive then
        act(2001, CUERVO_DOUBLE_JUMP_TRAVEL)
    elseif CUERVO_DOUBLE_JUMP_ACTIVE == TRUE and hkbGetVariable("MoveSpeedLevel") > 0 then
        act(2001, CUERVO_DOUBLE_JUMP_TRAVEL)
    end
    return r
end

-- The behavior graph has no WallJumpStart -> WallJumpReady transition (vanilla
-- allows one wall kick per flight), so a W_WallJumpReady fired during a kick is
-- dropped: after our kick the wall jump failed, after a wall jump our kick
-- failed - only two take-offs at a wall. Route it through Jump_Loop
-- (WallJumpStart_to_Jump_Loop exists) and fire it on the next Jump_Loop update.
CUERVO_IN_WALL_START = FALSE
CUERVO_PENDING_WALL_READY = FALSE

CUERVO_VANILLA_WallJumpStart_onActivate = WallJumpStart_onActivate
WallJumpStart_onActivate = function()
    CUERVO_IN_WALL_START = TRUE
    CUERVO_WALL_KICK_FRAME = 0
    local slot = hkbGetVariable("Selector_WallJumpType")
    if cuervoDashPreviousSelector ~= nil and not cuervoDashInLate and slot >= 6 and slot <= 13 then
        cuervoDashElapsed = 0
        act(DisallowAdditiveTurning, TRUE)
    elseif cuervoWallJumpTaken and CUERVO_DOUBLE_JUMP_USED == FALSE
        and slot >= CUERVO_WALL_FIRST_SLOT and slot < CUERVO_WALL_FIRST_SLOT + 5 then
        cuervoWallKickElapsed = 0
        cuervoWallFollowupEnding = false
        cuervoChainLanding = true
    end
    return CUERVO_VANILLA_WallJumpStart_onActivate()
end

CUERVO_VANILLA_WallJumpStart_onDeactivate = WallJumpStart_onDeactivate
WallJumpStart_onDeactivate = function()
    CUERVO_IN_WALL_START = FALSE
    CuervoFinishDirectedKick()
    CuervoRestoreWallKickSelector()
    if cuervoDashElapsed ~= nil and not cuervoDashInLate then
        CuervoFinishAirDash()
    end
    if cuervoFollowupSlot ~= nil and not cuervoFollowupInLate then
        CuervoFinishFollowupJump()
    end
    return CUERVO_VANILLA_WallJumpStart_onDeactivate()
end

local CuervoVanillaLateUpdate = WallJumpCancelLate_onUpdate
local CuervoVanillaLateDeactivate = WallJumpCancelLate_onDeactivate
WallJumpCancelLate_onUpdate = function()
    if cuervoDashInLate or cuervoFollowupInLate then
        if not cuervoLateActive then
            cuervoLateActive = true
            CUERVO_VANILLA_WallJumpStart_onActivate()
            if cuervoDashInLate then
                cuervoDashElapsed = 0
                act(DisallowAdditiveTurning, TRUE)
            end
        end
        if cuervoDashInLate then return CuervoUpdateAirDash() end
        return CuervoUpdateFollowupJump()
    end
    return CuervoVanillaLateUpdate()
end

WallJumpCancelLate_onDeactivate = function()
    if cuervoLateActive then
        cuervoLateActive = false
        if cuervoDashInLate then CuervoFinishAirDash() end
        if cuervoFollowupInLate then CuervoFinishFollowupJump() end
        return CUERVO_VANILLA_WallJumpStart_onDeactivate()
    end
    return CuervoVanillaLateDeactivate()
end

-- Vanilla starts a jump attack through several entry points and uses three
-- event names: W_JumpAttack_Start_Falling, _F and _D. All of them must feed
-- CuervoJumpAttackBuff, or the jump relics work only for some jump directions.
function CuervoIsJumpAttackStart(event)
    return event == "W_JumpAttack_Start_Falling"
        or event == "W_JumpAttack_Start_Falling_F"
        or event == "W_JumpAttack_Start_Falling_D"
end

CUERVO_VANILLA_ExecEventAllBody = ExecEventAllBody
ExecEventAllBody = function(event)
    if CuervoIsJumpAttackStart(event) then
        CuervoJumpAttackBuff()
    end
    if event == "W_WallJumpReady" then
        if cuervoTryingVanillaWallJump and CUERVO_DUSKBLOODS_AIRJUMP == true
            and env(GetSpEffectID, CUERVO_DOUBLE_JUMP_SPEFFECT) == TRUE then
            cuervoWallReady = true
        end
        if CUERVO_IN_WALL_START == TRUE then
            CUERVO_PENDING_WALL_READY = TRUE
            return CUERVO_VANILLA_ExecEventAllBody("W_Jump_Loop")
        end
    elseif event == "W_WallJumpStart" and CUERVO_IN_VANILLA_WALL_READY == TRUE
        and CUERVO_DUSKBLOODS_AIRJUMP == true then
        if CUERVO_DOUBLE_JUMP_ACTIVE == TRUE then
            act(AddSpEffect, CUERVO_DOUBLE_JUMP_DODGE_SPEFFECT)
        end
        -- A native wall kick closes the chain only if Cuervo has already
        -- used the air jump. A stationary air jump after a wall also
        -- uses this vanilla animation path, so boost that final kick too.
        local finalKick = (cuervoWallReady and CUERVO_DOUBLE_JUMP_USED == TRUE)
            or (cuervoWallJumpTaken and CUERVO_DOUBLE_JUMP_ACTIVE == TRUE)
        if cuervoWallReady then
            cuervoWallJumpTaken = true
            cuervoWallReady = false
        end
        if finalKick or (cuervoWallJumpTaken and CUERVO_DOUBLE_JUMP_USED == FALSE) then
            cuervoWallKickSelector = hkbGetVariable("Selector_WallJumpType")
            local slotBase = finalKick and 14 or CUERVO_WALL_FIRST_SLOT
            SetVariable("Selector_WallJumpType", slotBase + cuervoWallKickSelector)
        end
    end
    return CUERVO_VANILLA_ExecEventAllBody(event)
end

-- The jump-attack behavior states fire the falling event through hkbFireEvent
-- (research/hks/c0000.lua lines 25834-25850, 27718+), bypassing ExecEventAllBody.
CUERVO_VANILLA_hkbFireEvent = hkbFireEvent
hkbFireEvent = function(event, ...)
    -- The stock 145 TAE flag ends on frame 26, before any wall HKX ends.
    if event == "W_Jump_Loop"
        and (cuervoHoldWallPose or (cuervoDashElapsed ~= nil and not cuervoDashExiting)) then
        return
    end
    if CuervoIsJumpAttackStart(event) then
        CuervoJumpAttackBuff()
    end
    return CUERVO_VANILLA_hkbFireEvent(event, ...)
end

-- JumpAttack_Start_Falling_*_onUpdate starts the attack through ExecEventNoReset
-- (research/hks/c0000.lua lines 26781-26798, 27068-27337), a third path.
CUERVO_VANILLA_ExecEventNoReset = ExecEventNoReset
ExecEventNoReset = function(event, ...)
    if CuervoIsJumpAttackStart(event) then
        CuervoJumpAttackBuff()
    end
    return CUERVO_VANILLA_ExecEventNoReset(event, ...)
end

CUERVO_VANILLA_Jump_Loop_onUpdate = Jump_Loop_onUpdate
Jump_Loop_onUpdate = function()
    if CuervoLandChain() then return end
    if cuervoDashPreviousSelector ~= nil and not cuervoDashExiting then return end
    if CuervoTryWallFollowup() then return end
    if CUERVO_PENDING_WALL_READY == TRUE then
        -- The same WallJumpStart state is used for the dash and every kick.
        -- Wait until its old selector is no longer active before re-entering.
        if CUERVO_IN_WALL_START == TRUE then
            return
        end
        CUERVO_PENDING_WALL_READY = FALSE
        return CUERVO_VANILLA_ExecEventAllBody("W_WallJumpReady")
    end
    return CUERVO_VANILLA_Jump_Loop_onUpdate()
end

-- Passive bonus: +20% attack power for every jump attack of Cuervo (any weapon).
-- HeroIds.PassiveSpEffect + 6 (HeroBuildPipeline.ApplyPassiveMarker): x1.2 attack
-- power, timed; added when a jump attack starts, cleared shortly after landing so
-- follow-up ground attacks get no bonus.
CUERVO_JUMP_ATTACK_SPEFFECT = 710006
-- 1991 and 1992 send the same receipt to the attacker from the native jump-hit
-- event (state 2103, attack subcategory 102); starting an animation pays nothing.
CUERVO_RELIC_JUMP_STAMINA_MARKER = 710026
CUERVO_RELIC_JUMP_STAMINA_BUFF = 710027
CUERVO_RELIC_JUMP_STAMINA_INSTANT = 710028
CUERVO_RELIC_JUMP_HP_MARKER = 710029
CUERVO_RELIC_JUMP_HP_BUFF = 710030
CUERVO_RELIC_JUMP_HIT = 710041
-- 710033 is the extra jump attack damage while the ultimate's 15 s window is
-- active (CUERVO_RELIC_ULT_JUMP_FRAMES, owned by cuervo_dryleaf_ult.lua).
-- Cleared together with 710006 on landing.
CUERVO_RELIC_ULT_JUMP_ATTACK_BUFF = 710033
-- Calibration knob: grounded frames after which the bonus is cleared (the landing
-- hit lands on touch-down). ponytail: frame count, not seconds.
CUERVO_JUMP_ATTACK_CLEAR_FRAMES = 30
CUERVO_JUMP_ATTACK_ACTIVE = FALSE
-- Guard so one jump-attack press applies the buffs once: vanilla fires
-- W_JumpAttack_Start_Falling both through ExecEventAllBody (ExecJumpAttack) and
-- directly through hkbFireEvent (jump-attack behavior states), and both wrapped
-- entry points call CuervoJumpAttackBuff. Cleared on the ground.
CUERVO_JUMP_ATTACK_BUFF_FIRED = FALSE
CUERVO_JUMP_ATTACK_GROUND_FRAMES = 0
CUERVO_RELIC_JUMP_STAMINA_PENDING = FALSE
CUERVO_RELIC_JUMP_PAID = FALSE
CUERVO_RELIC_JUMP_WAS_GROUNDED = TRUE
-- Last seen JumpAttackForm: the Update fallback catches every jump attack even
-- when the behavior graph bypasses all three event entry points.
CUERVO_JUMP_ATTACK_FORM_LAST = 0

function CuervoJumpAttackBuff()
    if CUERVO_JUMP_ATTACK_BUFF_FIRED == TRUE then
        return
    end
    CUERVO_JUMP_ATTACK_BUFF_FIRED = TRUE
    local applied = FALSE
    -- Damage modifiers must be on before the hit is calculated.
    if env(1116, CUERVO_DOUBLE_JUMP_SPEFFECT) == TRUE then
        act(AddSpEffect, CUERVO_JUMP_ATTACK_SPEFFECT)
        applied = TRUE
    end
    if (CUERVO_RELIC_ULT_JUMP_FRAMES or 0) > 0 then
        act(AddSpEffect, CUERVO_RELIC_ULT_JUMP_ATTACK_BUFF)
        applied = TRUE
    end
    if applied == TRUE then
        CUERVO_JUMP_ATTACK_ACTIVE = TRUE
        CUERVO_JUMP_ATTACK_GROUND_FRAMES = 0
    end
end

function CuervoUpdateJumpHit(grounded)
    if grounded == FALSE and CUERVO_RELIC_JUMP_WAS_GROUNDED == TRUE then
        CUERVO_RELIC_JUMP_PAID = FALSE
    end
    CUERVO_RELIC_JUMP_WAS_GROUNDED = grounded
    if env(GetSpEffectID, CUERVO_RELIC_JUMP_HIT) == TRUE then
        act(ClearSpEffect, CUERVO_RELIC_JUMP_HIT)
        if CUERVO_RELIC_JUMP_PAID == FALSE then
            CUERVO_RELIC_JUMP_PAID = TRUE -- both blades / several enemies: once per flight
            if env(GetSpEffectID, CUERVO_RELIC_JUMP_HP_MARKER) == TRUE then
                act(AddSpEffect, CUERVO_RELIC_JUMP_HP_BUFF)
            end
            if env(GetSpEffectID, CUERVO_RELIC_JUMP_STAMINA_MARKER) == TRUE then
                CUERVO_RELIC_JUMP_STAMINA_PENDING = TRUE
            end
        end
    end
    if CUERVO_RELIC_JUMP_STAMINA_PENDING == TRUE and grounded == TRUE then
        CUERVO_RELIC_JUMP_STAMINA_PENDING = FALSE
        act(AddSpEffect, CUERVO_RELIC_JUMP_STAMINA_BUFF)
        act(AddSpEffect, CUERVO_RELIC_JUMP_STAMINA_INSTANT)
    end
end

CUERVO_JA_VANILLA_Update = Update
Update = function()
    local grounded = env(201)
    CuervoUpdateJumpHit(grounded)
    local jump_form = GetVariable("JumpAttackForm") or 0
    if jump_form > 0 and CUERVO_JUMP_ATTACK_FORM_LAST == 0 and grounded == FALSE then
        CuervoJumpAttackBuff()
    end
    CUERVO_JUMP_ATTACK_FORM_LAST = jump_form
    if CUERVO_JUMP_ATTACK_BUFF_FIRED == TRUE and grounded == TRUE then
        CUERVO_JUMP_ATTACK_BUFF_FIRED = FALSE
    end
    if CUERVO_JUMP_ATTACK_ACTIVE == TRUE then
        if grounded == TRUE then
            CUERVO_JUMP_ATTACK_GROUND_FRAMES = CUERVO_JUMP_ATTACK_GROUND_FRAMES + 1
            if CUERVO_JUMP_ATTACK_GROUND_FRAMES >= CUERVO_JUMP_ATTACK_CLEAR_FRAMES then
                CUERVO_JUMP_ATTACK_ACTIVE = FALSE
                act(ClearSpEffect, CUERVO_JUMP_ATTACK_SPEFFECT)
                act(ClearSpEffect, CUERVO_RELIC_ULT_JUMP_ATTACK_BUFF)
            end
        else
            CUERVO_JUMP_ATTACK_GROUND_FRAMES = 0
        end
    end
    return CUERVO_JA_VANILLA_Update()
end
