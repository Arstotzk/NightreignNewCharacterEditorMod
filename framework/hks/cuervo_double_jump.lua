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
local cuervoDuskbloodsPreviousMotionWeight = nil
local cuervoDuskbloodsPreviousJumpUseMotion = nil
local cuervoDuskbloodsForwardAngle = nil

local function CuervoRestoreDuskbloodsJumpMotion()
    if cuervoDuskbloodsPreviousMotionWeight ~= nil then
        SetVariable("JumpMotion_Override", cuervoDuskbloodsPreviousMotionWeight)
        SetVariable("JumpUseMotion_Bool", cuervoDuskbloodsPreviousJumpUseMotion)
        cuervoDuskbloodsPreviousMotionWeight = nil
        cuervoDuskbloodsPreviousJumpUseMotion = nil
    end
    cuervoDuskbloodsAirJumpActive = false
    cuervoDuskbloodsForwardAngle = nil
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

-- Second take-off in the air: the vanilla wall-jump kick (W_WallJumpReady ->
-- W_WallJumpStart), without a wall. Higher than a normal jump; the stick picks
-- the direction (WallJumpReady_onUpdate). Chosen by the owner 2026-11-11 over
-- W_Jump_N/F (normal height), W_SuperJump (spiritstream launch, far too high)
-- and W_Jump_FookShot (back flip, travels far).
function CuervoExecDoubleJump()
    if CUERVO_IN_VANILLA_WALL_READY == TRUE then
        return FALSE
    end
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
    CUERVO_DOUBLE_JUMP_ACTIVE = TRUE
    CuervoRestoreDuskbloodsJumpMotion()
    if CUERVO_DUSKBLOODS_AIRJUMP == true and GetVariable("IsLockon") ~= true
        and hkbGetVariable("MoveSpeedLevel") > 0 then
        cuervoDuskbloodsForwardAngle = hkbGetVariable("TurnAngle")
    end
    act(1001, STAMINA_REDUCE_RIDE_JUMP) -- same cost as the vanilla wall jump
    act(2002, CUERVO_DOUBLE_JUMP_DODGE_SPEFFECT)
    if CUERVO_DUSKBLOODS_AIRJUMP == true then
        act(2002, 710093) -- test-only positive control: addon enabled at takeoff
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
    SetVariable("Selector_WallContactType", CuervoDoubleJumpContactType())
    ExecEventAllBody("W_WallJumpReady")
    return TRUE
end

-- Jump states (JumpCommonFunction, Jump_Loop, SuperJumpLoop) already ask
-- ExecWallJump for a second jump in the air; extend it.
CUERVO_VANILLA_ExecWallJump = ExecWallJump
ExecWallJump = function()
    if CUERVO_VANILLA_ExecWallJump() == TRUE then
        CUERVO_DOUBLE_JUMP_ACTIVE = FALSE
        return TRUE
    end
    return CuervoExecDoubleJump()
end

-- Re-arm on the ground, like ISENABLE_WALLJUMP in the vanilla Update().
CUERVO_VANILLA_Update = Update
Update = function()
    if CUERVO_DOUBLE_JUMP_USED == TRUE and env(201) == TRUE then
        CUERVO_DOUBLE_JUMP_USED = FALSE
        CUERVO_DOUBLE_JUMP_ACTIVE = FALSE
        CuervoRestoreDuskbloodsJumpMotion()
    end
    if CUERVO_PENDING_WALL_READY == TRUE and env(201) == TRUE then
        CUERVO_PENDING_WALL_READY = FALSE
    end
    return CUERVO_VANILLA_Update()
end

-- Vanilla WallJumpReady_onUpdate re-picks Selector_WallContactType from
-- ContactWallAngle when the stick is held; in the open air that angle is stale.
-- The "kick back off the wall" variant (wall in front, input B) flies smoothly,
-- the "forward" one lurches (owner, 2026-11-12). So for our jump: turn the back
-- to the stick (act 2029, like the vanilla back jump in ExecJump) and play the
-- back kick - the character travels where the stick points.
CUERVO_VANILLA_WallJumpReady_onUpdate = WallJumpReady_onUpdate
WallJumpReady_onUpdate = function()
    local moving = hkbGetVariable("MoveSpeedLevel") > 0
    local lockon = GetVariable("IsLockon") == true
    local capturedForward = cuervoDuskbloodsForwardAngle ~= nil and not lockon
    if CUERVO_DUSKBLOODS_AIRJUMP == true and CUERVO_DOUBLE_JUMP_ACTIVE == TRUE then
        act(2002, 710092) -- test-only positive control: our ready handler ran
    end
    if CUERVO_DOUBLE_JUMP_ACTIVE == FALSE or (not moving and not capturedForward) then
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
        local angle = moving and hkbGetVariable("TurnAngle") or cuervoDuskbloodsForwardAngle
        if CUERVO_DOUBLE_JUMP_FLIP == TRUE then
            act(2029, angle - 180)
        else
            act(2029, angle)
        end
        local jumpType = CUERVO_DOUBLE_JUMP_WALL_TYPE
        -- Slot 5 exists only in the offline Duskbloods test behavior graph.
        -- No-stick, locked-on and actual wall kicks still use the baseline clips.
        if CUERVO_DUSKBLOODS_AIRJUMP == true and jumpType == 1
            and CUERVO_DOUBLE_JUMP_WALL_CONTACT == 1
            and env(1116, CUERVO_DOUBLE_JUMP_SPEFFECT) == TRUE then
            jumpType = 5
            -- The WallJumpStart layer binds its weight to JumpMotion_Override
            -- (normally 0.01). Use the authored arc, not a 1%-weight blend.
            if not cuervoDuskbloodsAirJumpActive then
                cuervoDuskbloodsPreviousMotionWeight = hkbGetVariable("JumpMotion_Override")
                cuervoDuskbloodsPreviousJumpUseMotion = hkbGetVariable("JumpUseMotion_Bool")
                act(2002, 710090) -- test-only: mark HKS selector 5 before firing it
            end
            cuervoDuskbloodsAirJumpActive = true
            SetVariable("JumpMotion_Override", 1.0)
            SetVariable("JumpUseMotion_Bool", false)
        end
        SetVariable("Selector_WallJumpType", jumpType)
    end
    -- The custom HKX carries its own arc. Do not double it with
    -- the legacy wall-kick multiplier.
    act(2001, cuervoDuskbloodsAirJumpActive and 1 or CUERVO_DOUBLE_JUMP_TRAVEL)
    ExecEventAllBody("W_WallJumpStart")
end

-- WallJumpStart_onUpdate calls act(2018) (LockonFixedAngleCancel) every frame,
-- which spins the character back around mid-kick. Drop it during our jump, but
-- not while locked on: without it the lock-on turns the character to the target.
-- ponytail: wraps the engine act() globally; one compare per call.
CUERVO_VANILLA_act = act
act = function(id, ...)
    if id == 2018 and CUERVO_DOUBLE_JUMP_ACTIVE == TRUE and GetVariable("IsLockon") ~= true then
        return
    end
    return CUERVO_VANILLA_act(id, ...)
end

-- WallJumpStart_onUpdate resets act(2001) to ~1 every frame; keep our boost.
CUERVO_VANILLA_WallJumpStart_onUpdate = WallJumpStart_onUpdate
WallJumpStart_onUpdate = function()
    CUERVO_WALL_KICK_FRAME = CUERVO_WALL_KICK_FRAME + 1
    if not cuervoDuskbloodsAirJumpActive
        and CUERVO_WALL_KICK_CANCEL_FRAMES > 0 and CUERVO_WALL_KICK_FRAME == CUERVO_WALL_KICK_CANCEL_FRAMES
        and CUERVO_PENDING_WALL_READY == FALSE
        and env(1116, CUERVO_DOUBLE_JUMP_SPEFFECT) == TRUE
        and (CUERVO_DOUBLE_JUMP_USED == FALSE or ISENABLE_WALLJUMP == TRUE) then
        ExecEventAllBody("W_Jump_Loop")
        return
    end
    local r = CUERVO_VANILLA_WallJumpStart_onUpdate()
    if cuervoDuskbloodsAirJumpActive then
        act(2001, 1)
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
    return CUERVO_VANILLA_WallJumpStart_onActivate()
end

CUERVO_VANILLA_WallJumpStart_onDeactivate = WallJumpStart_onDeactivate
WallJumpStart_onDeactivate = function()
    CUERVO_IN_WALL_START = FALSE
    CuervoRestoreDuskbloodsJumpMotion()
    return CUERVO_VANILLA_WallJumpStart_onDeactivate()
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
    if event == "W_WallJumpReady" and CUERVO_IN_WALL_START == TRUE then
        CUERVO_PENDING_WALL_READY = TRUE
        return CUERVO_VANILLA_ExecEventAllBody("W_Jump_Loop")
    end
    return CUERVO_VANILLA_ExecEventAllBody(event)
end

-- The jump-attack behavior states fire the falling event through hkbFireEvent
-- (research/hks/c0000.lua lines 25834-25850, 27718+), bypassing ExecEventAllBody.
CUERVO_VANILLA_hkbFireEvent = hkbFireEvent
hkbFireEvent = function(event, ...)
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
    if CUERVO_PENDING_WALL_READY == TRUE then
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
