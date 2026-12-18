-- Spawn a Sanchez with an attached, collision-free native drawable.
-- No stream override of any stock vehicle. Ctrl+Shift+J is a restore switch.
-- OPPRESSOR_CONTROLS_V1: __CONTROL_META__
local bindings={key={__CONTROL_KEYS__},pad={__CONTROL_PAD__}}
function bindings.padDown(input,i,releasing)
    local binding=bindings.pad[i]
    if binding=="" or type(input.pad_connected)~="function" or not input.pad_connected()
      or type(input.pad_is_down)~="function" then return false end
    local pad=input.pad_is_down
    if pad("LB") or pad("START") or pad("BACK") then return false end
    local trigger,button=string.match(binding,"^(R[TB])%+(.+)$")
    if trigger=="RT" then
        if type(input.pad_axis)~="function" or (tonumber(input.pad_axis("RT")) or 0)<(releasing and .28 or .45) then return false end
    elseif trigger=="RB" and not pad("RB") then return false end
    return pad(button or binding)==true
end
local BIKE = "0x10D323D555AC74DB" -- vise-validate: model-hash
local BODY = "0x450F449E3D93F610" -- vise-validate: model-hash
local FAN = "0x070995E13AB33A1E" -- vise-validate: model-hash
local job = nil
local active = nil
local parked = {}
local byVehicle = {}
local serviceIndex = 0
local serviceClock = 0

local function managedPart(h)
    if not h then return false end
    if byVehicle[h] then return true end
    for _,a in ipairs(parked) do
        if h==a.obj or h==a.fan then return true end
    end
    return false
end
local armed = false
local restoreArmed = false
local late = {}

local function call(name, sig, ...)
    local ok, a, b, c = pcall(vise.native.call, name, sig, ...)
    if not ok then return nil end
    return a, b, c
end
local function exists(e)
    return type(e) == "string" and vise.native.handle_valid(e)
       and call("ENTITY::DOES_ENTITY_EXIST", "h->b", e) == true
end
local function modelIs(e, name)
    if not exists(e) then return false end
    return string.upper(tostring(call("ENTITY::GET_ENTITY_MODEL", "h->u64", e))) == string.upper(name)
end
local function coord(e, dz)
    local x,y,z = call("ENTITY::GET_OFFSET_FROM_ENTITY_IN_WORLD_COORDS", "h,v3->v3", e, 0, 0, dz)
    if type(x) == "number" and type(y) == "number" and type(z) == "number" then return x,y,z end
    return nil
end
local function near(x,y,z,r,hash)
    for _, flags in {70, 0} do
        local h = call("VEHICLE::GET_CLOSEST_VEHICLE", "v3,f32,u64,i32->h", x,y,z,r,hash,flags)
        if exists(h) and (hash == 0 or modelIs(h,hash)) then return h end
    end
    return nil
end
local function findBody(x,y,z)
    for _, mission in {false,true} do
        local h = call("OBJECT::GET_CLOSEST_OBJECT_OF_TYPE", "v3,f32,u64,u64,b->h",x,y,z,0.45,BODY,0,mission)
        if modelIs(h,BODY) then return h end
    end
    return nil
end
local function findFan(x,y,z)
    local h=call("OBJECT::GET_CLOSEST_OBJECT_OF_TYPE","v3,f32,u64,u64,b->h",x,y,z,1.05,FAN,0,true)
    if modelIs(h,FAN) then return h end
    h=call("OBJECT::GET_CLOSEST_OBJECT_OF_TYPE","v3,f32,u64,u64,b->h",x,y,z,1.05,FAN,0,false)
    if modelIs(h,FAN) then return h end
    return nil
end
local function dropFan(e)
    if modelIs(e,FAN) then
        call("ENTITY::DETACH_ENTITY","h,b,b->",e,false,false)
        call("OBJECT::DELETE_OBJECT","buf->",buffer.fromstring(e))
    end
end
local function finishFanLoad(a,cleanup)
    local j=a.fanJob
    if not j then return end
    if cleanup and j.pending then
        table.insert(late,{x=j.x,y=j.y,z=j.z,t=12,kind="fan"})
    end
    call("STREAMING::SET_MODEL_AS_NO_LONGER_NEEDED","u64->",FAN)
    a.fanJob=nil
end
local function drop(e)
    if modelIs(e,BODY) then
        call("ENTITY::DETACH_ENTITY", "h,b,b->",e,false,false)
        call("OBJECT::DELETE_OBJECT","buf->",buffer.fromstring(e))
    end
end
local function discardStagedBike(veh)
    if modelIs(veh,BIKE) then
        call("VEHICLE::DELETE_VEHICLE","buf->",buffer.fromstring(veh))
    end
end
local function release()
    call("STREAMING::SET_MODEL_AS_NO_LONGER_NEEDED","u64->",BIKE)
    call("STREAMING::SET_MODEL_AS_NO_LONGER_NEEDED","u64->",BODY)
end
local beltPed=nil
local beltPending=false
local function releaseBelt()
    beltPending=true
    if beltPed and exists(beltPed) then
        local ok=pcall(vise.native.call,"PED::SET_PED_CAN_BE_KNOCKED_OFF_VEHICLE","h,i32->",beltPed,0)
        if not ok then return end
    end
    beltPed=nil
    beltPending=false
end
local function engageBelt(ped)
    if beltPed==ped and not beltPending then return end
    if beltPed then releaseBelt() end
    if not beltPed and pcall(vise.native.call,"PED::SET_PED_CAN_BE_KNOCKED_OFF_VEHICLE","h,i32->",ped,1) then
        beltPed=ped
    end
end
-- Original GTA VI veh_core afterburner, including its own core/burst textures,
-- 3D flame layers and throttle evolution. The base game supplies all art.
local JET_BANK, JET_FX, JET_THROTTLE=0x8D7EEA35,0xF9CAF3EA,0xEA0151DC
local JET_START="0x5841BD5608DDAE5F" -- actual looped entity variant for build 1.0.2.1
local JET_STOP="0xF774ECC4DD68F0C5"
local function clearExhaust(a,unloadBank)
    if a.exhaust then
        pcall(vise.native.call,JET_STOP,"i32,b->",a.exhaust,false)
        a.exhaust=nil
    end
    a.fxThrottle=nil
    a.fxLook=nil
    a.fxClock=0
    if unloadBank and a.fxRequested then
        call("STREAMING::REMOVE_NAMED_PTFX_ASSET","u32->",JET_BANK)
        a.fxRequested=false
    end
end
local function stopJetAudio(a)
    if a.jetVoice then
        if vise.audio and type(vise.audio.stop)=="function" then pcall(vise.audio.stop,a.jetVoice) end
        a.jetVoice=nil
    end
    a.jetMode=nil
    a.jetWanted=nil
    a.jetWantedTime=0
end
local function releaseStockHeadlight(a)
    if not a or not a.ownsLightManager then return end
    local activeManager=call("GRAPHICS::_IS_CUSTOM_LIGHTS_ACTIVE","->b")
    local count=call("GRAPHICS::_GET_MANAGED_LIGHT_COUNT","->i32")
    if a.managedHeadlight and activeManager==true and count==1 then
        call("GRAPHICS::_SET_LIGHT_VISIBLE","i32,b->",a.managedHeadlight,false)
        count=call("GRAPHICS::_REMOVE_POSITIONED_LIGHT","i32->i32",a.managedHeadlight)
    end
    -- Do not tear down the shared system while another owner has live lights.
    if count==0 then call("GRAPHICS::_DEACTIVATE_SCRIPT_LIGHTS","->") end
    a.managedHeadlight=nil;a.ownsLightManager=nil;a.headlightMode=nil;a.headlightWait=nil
end
local function restore(a)
    if not a then return end
    if a==active then
        if beltPed then releaseBelt() end
        active=nil
    end
    byVehicle[a.veh]=nil
    for i=#parked,1,-1 do
        if parked[i]==a then table.remove(parked,i);break end
    end
    releaseStockHeadlight(a)
    clearExhaust(a,true)
    stopJetAudio(a)
    finishFanLoad(a,true)
    if a.fan then dropFan(a.fan) end
    if modelIs(a.veh, BIKE) then
        call("ENTITY::RESET_ENTITY_ALPHA","h->",a.veh)
    end
    drop(a.obj)
end
local function fail(reason)
    if job ~= nil then
        if job.veh then
            discardStagedBike(job.veh)
        elseif job.stage=="bike" then
            table.insert(late,{x=job.x,y=job.y,z=job.stageZ,t=12,kind="bike"})
        end
        if job.obj then
            drop(job.obj)
        elseif job.stage == "prop" then
            -- Creation is asynchronous. Reap only the unique add-on model at our request point.
            table.insert(late,{x=job.x,y=job.y,z=job.z+.15,t=18})
        end
    end
    job = nil
    release()
    vise.log("Oppressor: " .. reason .. "; spawn cancelled")
end
local function start()
    if #late > 0 then return end
    if call("STREAMING::IS_MODEL_VALID","u64->b",BODY) ~= true then
        vise.log("Oppressor: VFS has not registered the replacement body; no vehicle spawned")
        return
    end
    local ped = call("PLAYER::PLAYER_PED_ID","->h")
    if not exists(ped) or exists(call("PED::GET_VEHICLE_PED_IS_USING","h,b->h",ped,false)) then return end

    local h = call("ENTITY::GET_ENTITY_HEADING","h->f32",ped)
    if type(h) ~= "number" then return end
    local height = buffer.create(4)
    for _,offset in ipairs({{0,5},{3.5,5},{-3.5,5},{0,8.5},{3.5,8.5},{-3.5,8.5}}) do
        local x,y,z=call("ENTITY::GET_OFFSET_FROM_ENTITY_IN_WORLD_COORDS","h,v3->v3",ped,offset[1],offset[2],0)
        if type(x)=="number" and type(y)=="number" and type(z)=="number"
          and call("MISC::GET_GROUND_Z_AND_NORMAL_FOR_3D_COORD","v3,buf,u64->b",x,y,z+1.5,height,0)==true then
            local gz=buffer.readf32(height,0)
            local stageZ=gz-28
            local spawnZ=gz+.48
            local clear=true
            -- Some game queries can exclude invisible vehicles, so check our fleet too.
            for _,a in ipairs(parked) do
                local bx,by,bz=coord(a.veh,0)
                if bx and (bx-x)^2+(by-y)^2<3^2 and math.abs(bz-spawnZ)<3 then clear=false;break end
            end
            if clear and gz==gz and math.abs(gz-z)<=2.0 and stageZ>=-150
              and not near(x,y,stageZ,2.6,0) and not near(x,y,stageZ,2.6,BIKE)
              and not near(x,y,spawnZ,2.6,0) and not near(x,y,spawnZ,2.6,BIKE)
              and not findBody(x,y,spawnZ+.15) then
                call("STREAMING::REQUEST_MODEL","u64->",BODY)
                call("STREAMING::REQUEST_MODEL","u64->",BIKE)
                job={stage="load",x=x,y=y,z=spawnZ,stageZ=stageZ,h=h,t=0,checks=0}
                return
            end
        end
    end
    vise.log("Oppressor: move to a clear, level spot to spawn another bike")
end

local function xyz(x,y,z)
    if type(x) ~= "number" or type(y) ~= "number" or type(z) ~= "number" then return nil end
    if x ~= x or y ~= y or z ~= z or math.abs(x) > 100000 or math.abs(y) > 100000 or math.abs(z) > 100000 then return nil end
    return {x,y,z}
end
-- Opt-in, local fictional flight mode for the converted bike only.
-- This changes velocity and heading while active. Collision and gravity remain game-owned.
local function flightAxis(pos,neg)
    if pos==neg then return 0 end
    return pos and 1 or -1
end
-- Use VISE's existing SDL/XInput bridge, no controller emulation or rebinding.
local function hyperStick(x,dead)
    local mag=math.abs(x)
    if mag<=dead then return 0 end
    return (x<0 and -1 or 1)*(mag-dead)/(1-dead)
end
local function flightInput(input,keyboardBoost,commandChord,hyper)
    local function key(k) return input.is_key_down(k) end
    local throttle=key(0x57) and 1 or 0
    local brake=key(0x53)
    local yaw=flightAxis(key(0x41),key(0x44))
    local pitch=flightAxis(key(0x20) and not commandChord,key(0x11) and not commandChord)
    local boosting=keyboardBoost
    if not commandChord and type(input.pad_connected)=="function"
        and type(input.pad_axis)=="function" and type(input.pad_is_down)=="function"
        and input.pad_connected() and not input.pad_is_down("START") then
        local function axis(name,low)
            local x=input.pad_axis(name)
            return type(x)=="number" and x==x and math.clamp(x,low,1) or 0
        end
        local rt=axis("RT",0)
        if rt>.035 then throttle=math.max(throttle,(rt-.035)/.965) end
        brake=brake or axis("LT",0)>.20
        local sx,sy=axis("LX",-1),axis("LY",-1)
        if hyper then sx,sy=hyperStick(sx,.18),hyperStick(sy,.16) end
        if yaw==0 then yaw=-sx end -- Positive stick right = negative game heading.
        if pitch==0 then pitch=-sy end -- Pull back to climb, push forward to dive.
        boosting=boosting or bindings.padDown(input,6,false)
    end
    return {throttle=throttle,brake=brake,yaw=yaw,pitch=pitch,roll=0,lift=0,boost=boosting==true}
end
local function towards(v,target,max)
    return v+math.clamp(target-v,-max,max)
end
local function smooth(v,target,k,dt)
    return v+(target-v)*(1-math.exp(-k*dt))
end
local FLIGHT_NORMAL_TOP=350/3.6
local FLIGHT_BOOST_TOP=550/3.6
local FLIGHT_SPEED_GUARD=FLIGHT_BOOST_TOP+11
local HYPER_NORMAL_TOP=3000/3.6
local HYPER_BOOST_TOP=5000/3.6
local function flightSpeedGuard(hyper,speed)
    if hyper then return HYPER_BOOST_TOP*1.12+11 end
    if speed>FLIGHT_BOOST_TOP then return math.max(FLIGHT_SPEED_GUARD,speed*1.12+11) end
    return FLIGHT_SPEED_GUARD
end
local hyperKey={down=false}
local hyperHUD=nil
local function hyperPressed(key,down)
    local edge=down and not key.down
    key.down=down
    return edge
end
local function hyperPlanar(vx,vy,fx,fy,target,acceleration,dt)
    local forward=vx*fx+vy*fy
    local side=-vx*fy+vy*fx
    forward=towards(forward,target,acceleration)
    side=smooth(side,0,18,dt)
    if math.abs(side)<.03 then side=0 end
    return fx*forward-fy*side,fy*forward+fx*side
end
local function flightStep(f,s,i,dt)
    f.elapsed=f.elapsed+dt
    -- Boost is held, not timed. Brake and the low-altitude guard still win.
    f.boost=(i.boost and not i.brake and s.agl>1.6) and 1 or 0
    local ground=s.z-s.agl
    local contact=f.contactAGL or .60
    -- The hidden host still has tires. Keep them clear while gliding,
    -- including the braking portion of a manual landing.
    local liveSpeed=math.max(s.horizontal,math.abs(f.speed))
    -- Deliberate brake hold only: stop fully before engaging reverse.
    local reverseHeld=i.brake and i.throttle<=0 and not i.reverseBlocked and not i.boost
    if not reverseHeld then
        f.reverseHold=0;f.reversing=false
    elseif not f.reversing then
        if s.horizontal<.55 and math.abs(f.speed)<.15 then
            f.reverseHold=(f.reverseHold or 0)+dt
            f.reversing=f.reverseHold>=.42
        else
            f.reverseHold=0
        end
    end
    local wantsDrive=f.reversing or (not i.brake and (i.throttle>0 or f.boost>0))
    -- Engine-on movement always maintains clearance, even at a standstill.
    -- Only the engine-off path hands off to the stock stand.
    local clearance=.36+.16*math.clamp((liveSpeed-3)/22,0,1)
    local floor=ground+contact+clearance
    do
        f.pitch=smooth(f.pitch,i.pitch*math.rad(i.hyper and 30 or 24),i.hyper and 13 or 7.2,dt)
        -- Arc into a turn and roll out of it instead of snapping the heading.
        local cruise=math.clamp(liveSpeed/34,0,1)
        local handling=math.clamp(FLIGHT_BOOST_TOP/math.max(FLIGHT_BOOST_TOP,liveSpeed),.16,1)
        if i.hyper then
            handling=math.clamp(FLIGHT_BOOST_TOP/math.max(FLIGHT_BOOST_TOP,liveSpeed),.58,1)*1.55
        end
        local turnTarget=i.yaw*(1.44-.58*cruise)*handling
        if i.hyper and i.yaw==0 then
            f.turnRate=0 -- neutral steering holds the new heading immediately
        else
            f.turnRate=smooth(f.turnRate or 0,turnTarget,i.hyper and 13 or (i.yaw==0 and 7.7 or 7.1),dt)
        end
        local air=math.clamp((s.agl-contact-.65)/1.45,0,1)
        f.bank=smooth(f.bank,-math.clamp(f.turnRate/1.44,-1,1)*math.rad(32)*cruise*air,i.hyper and 11 or 6.6,dt)
        f.yaw=(f.yaw+f.turnRate*dt+math.pi)%(2*math.pi)-math.pi
        -- Pitch for thrust and the model is resolved together below.
        -- Altitude setpoint is maintained after horizontal drive is resolved.
        if f.phase=="takeoff" and (s.agl>contact+.15 or f.elapsed>.9) then f.phase="fly" end
    end
    local boosting=f.boost>0 and not i.brake
    local normalTop=i.hyper and HYPER_NORMAL_TOP or FLIGHT_NORMAL_TOP
    local boostTop=i.hyper and HYPER_BOOST_TOP or FLIGHT_BOOST_TOP
    local targetSpeed=f.reversing and -(50/3.6) or (i.brake and 0 or (boosting and boostTop or i.throttle*normalTop))
    -- From a stationary Ctrl touchdown, lift before applying flight thrust.
    if not wantsDrive or s.agl<contact+.12 then
        f.clearForThrust=false
    elseif s.agl>=contact+.27 then
        f.clearForThrust=true
    end
    if wantsDrive and not f.clearForThrust and s.agl<contact+.27 then targetSpeed=0 end
    -- No autonomous forward creep: back off throttle to slow and hover.
    local speedRate=f.reversing and 8 or (f.speed<0 and not wantsDrive and 15) or (i.brake and 32) or
        (boosting and 35 or (targetSpeed<f.speed and 8.8 or 16))
    local hyperMotion=i.hyper or f.speed>FLIGHT_BOOST_TOP+.01 or s.horizontal>FLIGHT_SPEED_GUARD
    local released=not wantsDrive and not i.brake
    local coasting=released and f.speed>=0
    if hyperMotion and not f.reversing and not (i.hyper and released) and not coasting then
        local rate=i.brake and 490 or (targetSpeed<f.speed and 310 or (boosting and 445 or 290))
        speedRate=rate
    end
    -- Blend the rider's airbrake in, then taper drag as speed falls.
    -- Collision recovery keeps its original stronger braking path.
    local airbraking=i.brake and not i.collisionBrake and not f.reversing
    if airbraking then
        f.airBrake=smooth(f.airBrake or 0,1,5.5,dt)
        local drag=math.clamp(math.max(0,f.speed)*(.95+ (hyperMotion and .1 or 0)),
            hyperMotion and 14 or 10,hyperMotion and 260 or 62)
        speedRate=math.max(8.8,drag*f.airBrake)
    else
        f.airBrake=0
    end
    local coastLoss=0
    if coasting then
        -- Ease drag in on release, then reduce it as speed drops.
        f.coastBlend=smooth(f.coastBlend or 0,1,5.5,dt)
        local drag=hyperMotion and math.min(235,7+.52*liveSpeed)
          or math.min(58,3+.53*liveSpeed)
        speedRate=drag*f.coastBlend
        coastLoss=speedRate*dt
    else
        f.coastBlend=0
    end
    f.speed=towards(f.speed,targetSpeed,speedRate*dt)
    local fx,fy=-math.sin(f.yaw),math.cos(f.yaw)
    local acceleration=(hyperMotion and (i.brake and 535 or 515) or (i.brake and 34 or (boosting and 36 or 29)))*dt
    if airbraking then acceleration=math.max(acceleration,(speedRate+6)*dt) end
    local nosePitch=f.rotationUnavailable and 0 or f.pitch*math.clamp((s.agl-contact-.10)/.48,0,1)
    local horizontalSpeed=f.speed
    local pitchedDrive=targetSpeed>0 and f.speed>0 and math.abs(nosePitch)>.001
    local verticalCap=i.hyper and 35 or 20; local vgoal
    if pitchedDrive then
        horizontalSpeed=f.speed*math.cos(nosePitch)
        vgoal=math.clamp(f.speed*math.sin(nosePitch),-verticalCap,verticalCap)
        f.goal=math.max(floor,s.z)
    else
        local climb=f.pitch*(i.hyper and 72 or 50)+i.lift*3.9
        local lead=verticalCap/3.15
        f.goal=math.max(floor,math.clamp(f.goal+climb*dt,s.z-lead,s.z+lead))
        vgoal=math.clamp((f.goal-s.z)*3.15,-verticalCap,verticalCap)
    end
    -- Start braking high enough to preserve low-hover clearance even
    -- after a long dive. Keep the old gentle close-to-ground limits below.
    local room=math.max(0,s.z-floor-.18)
    vgoal=math.max(vgoal,-math.sqrt(2*12.0*room))
    if s.agl<contact+clearance+.27 then
        -- Ease out of a steep descent before the physical wheels can bite.
        vgoal=math.max(vgoal,math.clamp((contact+clearance-s.agl)*5,-1.35,3.0))
    end
    if s.agl<contact+.70 then
        vgoal=math.max(vgoal,-1.10)
        if s.agl<contact+.075 and vgoal<=0 then vgoal=0 end
    end
    local vx,vy
    if coasting then
        -- Let existing momentum fade without adding thrust in a new direction.
        local ratio=math.max(0,s.horizontal-coastLoss)/math.max(.001,s.horizontal)
        vx,vy=s.vx*ratio,s.vy*ratio
    elseif hyperMotion and not f.reversing then
        vx,vy=hyperPlanar(s.vx,s.vy,fx,fy,horizontalSpeed,acceleration,dt)
    else
        vx,vy=towards(s.vx,fx*horizontalSpeed,acceleration),towards(s.vy,fy*horizontalSpeed,acceleration)
    end
    return {
      x=vx,y=vy,
      z=towards(s.vz,vgoal,(i.hyper and 57 or 32)*dt), yaw=f.yaw, pitch=nosePitch
    }
end
local function stopFlight(a,why)
    if a.flight then
        a.flight=nil
        if beltPed then releaseBelt() end
        vise.log("Oppressor flight: "..why.."; stock physics resumed")
    end
end
local function flightNative(name,sig,...)
    local ok=pcall(vise.native.call,name,sig,...)
    return ok
end
local function engineRunning(vehicle)
    return call("VEHICLE::GET_IS_VEHICLE_ENGINE_RUNNING","h->b",vehicle)
end
local function setEngine(vehicle,on)
    return flightNative("VEHICLE::SET_VEHICLE_ENGINE_ON","h,b,b,b->",vehicle,on,true,not on)
end
local function idleHover(a,ped,dt)
    if dt<=0 or dt>.12 then return end
    if not exists(ped) or call("CAMERA::IS_GAMEPLAY_CAM_RENDERING","->b")~=true
      or call("CAMERA::IS_SCREEN_FADED_IN","->b")~=true then return end
    local p,g=xyz(coord(a.veh,0)),xyz(coord(ped,0))
    local velocity=xyz(call("ENTITY::GET_ENTITY_VELOCITY","h->v3",a.veh))
    local agl=call("ENTITY::GET_ENTITY_HEIGHT_ABOVE_GROUND","h,b->f32",a.veh,true)
    if not p or not g or not velocity or type(agl)~="number" or agl~=agl then return end
    if (p[1]-g[1])^2+(p[2]-g[2])^2>28^2
       or agl<-.3 or agl>2.4 or velocity[1]^2+velocity[2]^2>3^2
       or call("ENTITY::IS_ENTITY_IN_WATER","h->b",a.veh)~=false then
        return
    end
    a.restAGL=a.restAGL or math.clamp(agl,.04,.80)
    local goal=math.clamp((a.restAGL+.36-agl)*3,-.8,1.3)
    -- Unoccupied: hold low hover only. No horizontal thrust or steering.
    flightNative("ENTITY::SET_ENTITY_VELOCITY","h,v3->",a.veh,
        towards(velocity[1],0,8*dt),towards(velocity[2],0,8*dt),towards(velocity[3],goal,23*dt))
end
local function updateFlight(a,dt,boost,commandChord,hyperTap)
    a.flightInput=nil
    a.rocketRider=nil
    a.wheelRider=nil
    if not a.confirmed then return end
    local ped=call("PLAYER::PLAYER_PED_ID","->h")
    local driver=call("VEHICLE::GET_PED_IN_VEHICLE_SEAT","h,i32,b->h",a.veh,-1,false)
    local driving=exists(ped) and driver==ped and call("PED::GET_VEHICLE_PED_IS_USING","h,b->h",ped,false)==a.veh
      and call("PED::IS_PED_SITTING_IN_VEHICLE","h,h->b",ped,a.veh)==true
    local running=engineRunning(a.veh)
    a.fxEngineRunning=running==true
    if running==false then a.crashLock=false;a.hyper=false end
    if not driving then
        a.hyper=false
        if a.flight then stopFlight(a,"rider dismounted") end
        if running==true and not a.crashLock and not a.summoning and not exists(driver) then idleHover(a,ped,dt) end
        return
    end
    if call("PED::IS_PED_RAGDOLL","h->b",ped)~=false
      or call("PED::IS_PED_DEAD_OR_DYING","h,b->b",ped,true)~=false
      or call("ENTITY::IS_ENTITY_IN_WATER","h->b",a.veh)~=false then
        if a.flight then a.crashLock=true;stopFlight(a,"rider or bike unavailable") end
        return
    end
    if call("CAMERA::IS_GAMEPLAY_CAM_RENDERING","->b")~=true
      or call("CAMERA::IS_SCREEN_FADED_IN","->b")~=true
      or vise.input.is_key_down(0x1b) then
        if a.flight then a.flight.last=nil end
        return
    end
    a.wheelRider=ped
    if running==nil then
        stopFlight(a,"engine state unavailable")
        if not a.engineReadWarned then
            a.engineReadWarned=true
            vise.log("Oppressor: engine state unavailable; hover not armed")
        end
        return
    end
    a.engineReadWarned=false
    if not running then stopFlight(a,"engine off");return end
    if dt<=0 then return end
    -- Shader/streaming hitches are not a reason to switch off hover.
    -- Re-read actual entity motion, then apply only a bounded correction.
    local hitch=dt>.12
    if hitch then dt=.05 end
    local pos=xyz(coord(a.veh,0))
    local velocity=xyz(call("ENTITY::GET_ENTITY_VELOCITY","h->v3",a.veh))
    local agl=call("ENTITY::GET_ENTITY_HEIGHT_ABOVE_GROUND","h,b->f32",a.veh,true)
    if not pos or not velocity or type(agl)~="number" or agl~=agl or agl<-.25 or agl==math.huge then
        stopFlight(a,"ground or velocity unavailable");return
    end
    local s={z=pos[3],agl=agl,vx=velocity[1],vy=velocity[2],vz=velocity[3],
       horizontal=math.sqrt(velocity[1]^2+velocity[2]^2)}
    local contact=a.restAGL or math.clamp(agl,.04,.80)
    if running~=true or a.crashLock then return end
    a.rocketRider=ped
    if not a.flight then
        if s.horizontal>4 or math.abs(s.vz)>2 or agl>2.2 then return end
        local forward=xyz(call("ENTITY::GET_OFFSET_FROM_ENTITY_IN_WORLD_COORDS","h,v3->v3",a.veh,0,1,0))
        if not forward or ((forward[1]-pos[1])^2+(forward[2]-pos[2])^2)<.3 then return end
        a.restAGL=contact
        a.flight={phase="takeoff",start=pos[3],goal=math.max(pos[3],pos[3]-agl+contact+.36),contactAGL=contact,
            yaw=math.atan2(-(forward[1]-pos[1]),forward[2]-pos[2]),pitch=0,bank=0,speed=s.horizontal,boost=0,elapsed=0}
        vise.log("Oppressor flight: engine on; hover engaged")
    end
    engageBelt(ped)
    if hyperTap and not commandChord and not a.bikeWheel
      and not vise.input.is_key_down(0x51)
      and not (vise.input.pad_is_down and vise.input.pad_is_down("LB")) then
        a.hyper=not a.hyper
        vise.log("Oppressor Hyper Mode: "..(a.hyper and "ON" or "OFF"))
    end
    local lastVertical=a.flight.last and math.abs(a.flight.last.z) or 0
    local verticalGuard=a.hyper and 41 or math.max(24,math.min(41,lastVertical+5))
    if s.horizontal>flightSpeedGuard(a.hyper,a.flight.speed) or math.abs(s.vz)>verticalGuard then
        a.crashLock=true;stopFlight(a,"speed guard");return
    end
    local flight=a.flight
    flight.bumpTimer=math.max(0,(flight.bumpTimer or 0)-dt)
    local hit=not hitch and not flight.hitchLast and flight.phase=="fly" and agl>2.4 and flight.elapsed>1.3
        and call("ENTITY::HAS_ENTITY_COLLIDED_WITH_ANYTHING","h->b",a.veh)==true
    if hit then
        local prev=flight.last
        local impulse=prev and math.sqrt((s.vx-prev.x)^2+(s.vy-prev.y)^2+(s.vz-prev.z+9.81*dt)^2) or 0
        if impulse>=15 then a.crashLock=true;stopFlight(a,"hard collision");return end
        if not flight.wasHit then
            flight.bumpTimer=.85
            flight.speed=math.min(flight.speed,s.horizontal)
            flight.goal=s.z
            flight.boost=0
            vise.log("Oppressor flight: bump; braking into hover")
        elseif flight.bumpTimer<.15 then
            flight.bumpTimer=.15
        end
    end
    flight.hitchLast=hitch
    if not hitch then flight.wasHit=hit end
    local i=flightInput(vise.input,boost,commandChord,a.hyper)
    i.reverseBlocked=flight.bumpTimer>0 or hitch or commandChord
    if flight.bumpTimer>0 then
        i.throttle=0;i.brake=true;i.boost=false;i.pitch=0;i.lift=0;i.collisionBrake=true
    end
    i.hyper=a.hyper==true; a.flightInput=i
    local out=flightStep(a.flight,s,i,dt)
    local f=a.flight
    local attitudeOK=false
    local pitchFloor=f.contactAGL or .60
    if not f.rotationUnavailable and agl>pitchFloor+.10 then
        -- GTA VI order 2 uses radians: X = pitch, Y = roll, Z = yaw.
        -- Fade in pitch clear of the ground. Pitch follows the same smoothed state as climb.
        -- The displayed pitch is shared with the thrust vector.
        -- Height fade keeps banking from bringing back hidden tire contact.
        local bankClearance=math.clamp((agl-pitchFloor-.52)/.85,0,1)
        local roll=f.bank*bankClearance
        attitudeOK=flightNative("ENTITY::SET_ENTITY_ROTATION","h,v3,i32,b->",a.veh,
            out.pitch,roll,out.yaw,2,true)
        if not attitudeOK then
            f.rotationUnavailable=true
            vise.log("Oppressor flight: pitch rotation rejected; using heading only")
        end
    end
    if not attitudeOK then attitudeOK=flightNative("ENTITY::SET_ENTITY_HEADING","h,f32->",a.veh,out.yaw) end
    flight.last=not hitch and out or nil
    if not attitudeOK or not flightNative("ENTITY::SET_ENTITY_VELOCITY","h,v3->",a.veh,out.x,out.y,out.z) then
        stopFlight(a,"the runner rejected a flight call")
    end
end

-- Read the same normal light group that SET_VEHICLE_LIGHTS switches.
-- Lazer samples supplied by the user's local game. Spatial mix, not a global audio override.
local function updateJetAudio(a,dt)
    local mix=vise.audio
    if not mix or type(mix.play_at)~="function" or type(mix.playing)~="function"
          or type(mix.move)~="function" or type(mix.stop)~="function" or type(mix.listener)~="function" then
        return
    end
    if not a.confirmed or not a.fxEngineRunning or a.crashLock then
        stopJetAudio(a);return
    end
    if a.jetUnavailable then return end
    local i=a.flightInput
    local want="idle"
    if a.flight and a.flight.boost>0 then want="boost"
    elseif i and not i.brake and i.throttle>.18 then want="thrust" end
    if want~=a.jetWanted then a.jetWanted=want;a.jetWantedTime=0 end
    a.jetWantedTime=a.jetWantedTime+math.max(0,dt)
    if a.jetVoice and want~=a.jetMode and a.jetWantedTime>=.10 then
        pcall(mix.stop,a.jetVoice)
        a.jetVoice=nil
    end
    local alive=a.jetVoice and mix.playing(a.jetVoice)
    a.jetPosClock=(a.jetPosClock or 0)+math.max(0,dt)
    if alive and a.jetPosClock<.07 then return end
    a.jetPosClock=0
    local lens=xyz(call("ENTITY::GET_OFFSET_FROM_ENTITY_IN_WORLD_COORDS","h,v3->v3",a.obj,0,-.92,.10))
    if not lens then stopJetAudio(a);return end
    local cam=xyz(call("CAMERA::GET_GAMEPLAY_CAM_COORD","->v3"))
    local rot=xyz(call("CAMERA::GET_GAMEPLAY_CAM_ROT","i32->v3",2))
    if not cam or not rot then stopJetAudio(a);return end
    mix.listener(cam[1],cam[2],cam[3],rot[3])
    if alive then
        mix.move(a.jetVoice,lens[1],lens[2],lens[3])
    else
        local scale=want=="boost" and .39 or (want=="thrust" and .315 or .25)
        local ok,id=pcall(mix.play_at,"oppressor_audio/lazer_"..want..".wav",lens[1],lens[2],lens[3],
          {volume=scale,near=4,far=34})
        if not ok or type(id)~="number" then
            a.jetUnavailable=true
            vise.log("Oppressor: jet audio unavailable; stock audio unchanged")
        else
            a.jetVoice=id;a.jetMode=want
        end
    end
end

-- Stock positioned spotlight from the game lighting system. No point-light approximation.
local function updateHeadlight(a,dt)
    if not a.confirmed or a.headlightUnavailable then return end
    a.headlightClock=(a.headlightClock or .09)+math.max(0,dt)
    if a.headlightClock>=.09 then
        a.headlightClock=0
        a.highBeam=call("VEHICLE::_GET_LIGHTS_STATE","h,u32->b",a.veh,0xE3A0BAC9)==true
        a.headlightOn=a.highBeam or call("VEHICLE::_GET_LIGHTS_STATE","h,u32->b",a.veh,0xC6A2C4F2)==true
    end
    if not a.headlightOn or call("CAMERA::IS_GAMEPLAY_CAM_RENDERING","->b")~=true then
        releaseStockHeadlight(a)
        return
    end
    local lens=xyz(call("ENTITY::GET_OFFSET_FROM_ENTITY_IN_WORLD_COORDS","h,v3->v3",a.obj,0,1.12,.454))
    local target=xyz(call("ENTITY::GET_OFFSET_FROM_ENTITY_IN_WORLD_COORDS","h,v3->v3",a.obj,0,2.12,a.highBeam and .420 or .382))
    if not lens or not target then releaseStockHeadlight(a);return end
    local dx,dy,dz=target[1]-lens[1],target[2]-lens[2],target[3]-lens[3]
    local len=math.sqrt(dx*dx+dy*dy+dz*dz)
    if len<.01 then releaseStockHeadlight(a);return end
    local manager=call("GRAPHICS::_IS_CUSTOM_LIGHTS_ACTIVE","->b")
    local count=call("GRAPHICS::_GET_MANAGED_LIGHT_COUNT","->i32")
    if type(manager)~="boolean" or type(count)~="number" or count<0 then return end
    if a.managedHeadlight and (not manager or count~=1 or
        call("GRAPHICS::_GET_MANAGED_LIGHT_TYPE","i32->i32",a.managedHeadlight)~=1) then
        -- Manager was reset or another owner entered. Never write through an old slot.
        a.managedHeadlight=nil;a.ownsLightManager=nil;a.headlightMode=nil
        a.headlightUnavailable=true
        return
    end
    if not a.managedHeadlight then
        if count~=0 or (manager and not a.ownsLightManager) then return end
        if not manager then
            if not a.ownsLightManager then
                if not pcall(vise.native.call,"GRAPHICS::_ACTIVATE_SCRIPT_LIGHTS","->") then
                    a.headlightUnavailable=true;return
                end
                a.ownsLightManager=true;a.headlightWait=0
            else
                a.headlightWait=(a.headlightWait or 0)+dt
                if a.headlightWait>2 then releaseStockHeadlight(a);a.headlightUnavailable=true end
            end
            return
        end
        local id=call("GRAPHICS::_ADD_MANAGED_LIGHT","->i32")
        if type(id)~="number" or id<0 or id%1~=0 then
            releaseStockHeadlight(a);a.headlightUnavailable=true;return
        end
        a.managedHeadlight=id
        local ok=pcall(vise.native.call,"GRAPHICS::_SET_PRESET_INDEX_OF_LIGHT","i32,i32->",id,0)
            and pcall(vise.native.call,"GRAPHICS::_SET_LIGHT_TYPE","i32,i32->",id,1)
        if not ok then releaseStockHeadlight(a);a.headlightUnavailable=true;return end
    end
    local id=a.managedHeadlight
    local ok=pcall(vise.native.call,"GRAPHICS::_SET_LIGHT_POSITION","i32,v3->",id,lens[1],lens[2],lens[3])
        and pcall(vise.native.call,"GRAPHICS::_SET_LIGHT_DIRECTION","i32,v3->",id,dx/len,dy/len,dz/len)
    if ok and a.headlightMode~=a.highBeam then
        local high=a.highBeam
        local ceiling=call("GRAPHICS::_GET_MANAGED_LIGHT_PRESET_MAX_INTENSITY","i32->f32",0)
        if type(ceiling)~="number" or ceiling~=ceiling or ceiling<.01 or ceiling>1000000 then ceiling=100 end
        ok=pcall(vise.native.call,"PLAYER::_SET_SPOT_LIGHT_INNER_ANGLE","i32,f32->",id,math.rad(high and 14 or 18))
            and pcall(vise.native.call,"PLAYER::_SET_SPOT_LIGHT_OUTER_ANGLE","i32,f32->",id,math.rad(high and 34 or 42))
            and pcall(vise.native.call,"GRAPHICS::_SET_LIGHT_INTENSITY","i32,f32->",id,ceiling*(high and .72 or .46))
            and pcall(vise.native.call,"GRAPHICS::_SET_LIGHT_COLOUR","i32,v3->",id,1,.96,.89)
            and pcall(vise.native.call,"GRAPHICS::_SET_LIGHT_VISIBLE","i32,b->",id,true)
        if ok then
            a.headlightMode=high
            if not a.headlightLogged then
                a.headlightLogged=true
                vise.log("Oppressor: stock positioned spotlight enabled")
            end
        end
    end
    if not ok then releaseStockHeadlight(a);a.headlightUnavailable=true end
end

local function updateExhaust(a,dt)
    if not a.fxEngineRunning or a.crashLock then
        if a.exhaust then clearExhaust(a,false) end
        return
    end
    if a.fxUnavailable then return end
    a.fxClock=(a.fxClock or 0)+dt
    if a.fxClock<.10 then return end
    local step=math.min(a.fxClock,.25)
    a.fxClock=0
    if not a.exhaust then
        local loaded=call("STREAMING::HAS_NAMED_PTFX_ASSET_LOADED","u32->b",JET_BANK)
        if loaded~=true then
            a.fxWait=(a.fxWait or 0)+step
            if not a.fxRequested then
                a.fxRequested=pcall(vise.native.call,"STREAMING::REQUEST_NAMED_PTFX_ASSET","u32->",JET_BANK)
            end
            if a.fxWait>2.5 then
                a.fxUnavailable=true
                releaseStockHeadlight(a)
    clearExhaust(a,true)
                vise.log("Oppressor exhaust: stock veh_core not available; flight unchanged")
            end
            return
        end
        if not pcall(vise.native.call,"GRAPHICS::USE_PARTICLE_FX_ASSET","u32->",JET_BANK) then
            a.fxUnavailable=true
            releaseStockHeadlight(a)
    clearExhaust(a,true)
            return
        end
        -- From the final native body: rear lip y=-.985, centre z=.060.
        -- Attach inside the nozzle, using the stock effect's local orientation.
        local args={JET_FX,a.obj,.002,-.962,.060,0,0,0,.18,false,false,false,false,0}
        local sig="u32,h,v3,v3,f32,b,b,b,b,i32->i32"
        local ok,h=pcall(vise.native.call,JET_START,sig,table.unpack(args))
        if not ok then
            ok,h=pcall(vise.native.call,"_UNNAMED::_0x5841BD5608DDAE5F",sig,table.unpack(args))
        end
        if not ok or type(h)~="number" or h==0 or h==-1 then
            a.fxUnavailable=true
            releaseStockHeadlight(a)
    clearExhaust(a,true)
            vise.log("Oppressor exhaust: stock afterburner did not start; flight unchanged")
            return
        end
        a.exhaust=h
        a.fxLevel=0
        call("GRAPHICS::SET_PARTICLE_FX_LOOPED_FAR_CLIP_DIST","i32,f32->",h,48.0)
        vise.log("Oppressor exhaust: stock afterburner attached inside rear nozzle")
    end
    local flight=a.flight
    local i=a.flightInput
    local pressing=flight and i and not i.brake and (flight.bumpTimer or 0)<=0
    local boostLook=pressing and flight.boost>0 or false
    local hyperLook=flight and a.hyper==true
    local look=hyperLook and (boostLook and "hyperBoost" or "hyper") or (boostLook and "boost" or "stock")
    if look~=a.fxLook then
        if hyperLook then
            -- Keep one emitter at the nozzle; both Hyper levels share the same purple.
            call("GRAPHICS::SET_PARTICLE_FX_LOOPED_COLOUR","i32,f32,f32,f32,b->",a.exhaust,.52,.045,1.0,true)
            call("GRAPHICS::SET_PARTICLE_FX_LOOPED_SCALE","i32,f32->",a.exhaust,boostLook and .40 or .31)
        elseif boostLook then
            call("GRAPHICS::SET_PARTICLE_FX_LOOPED_COLOUR","i32,f32,f32,f32,b->",a.exhaust,1.0,.32,.47,true)
            call("GRAPHICS::SET_PARTICLE_FX_LOOPED_SCALE","i32,f32->",a.exhaust,.216)
        elseif a.fxLook then
            call("GRAPHICS::SET_PARTICLE_FX_LOOPED_COLOUR","i32,f32,f32,f32,b->",a.exhaust,1.0,1.0,1.0,true)
            call("GRAPHICS::SET_PARTICLE_FX_LOOPED_SCALE","i32,f32->",a.exhaust,.18)
        end
        a.fxLook=look
    end
    local target=0.0
    if pressing then
        if boostLook then target=1.0
        elseif i.throttle>0 then target=(hyperLook and .96 or .78)*i.throttle
        elseif i.pitch>0 then target=hyperLook and .78 or .62 end
    end
    a.fxLevel=smooth(a.fxLevel or 0,target,target==0 and 12 or 17,step)
    if math.abs(a.fxLevel-target)<.025 then a.fxLevel=target end
    if a.fxThrottle==nil or math.abs(a.fxLevel-a.fxThrottle)>=.035 or (a.fxLevel==target and a.fxLevel~=a.fxThrottle) then
        if not pcall(vise.native.call,"GRAPHICS::SET_PARTICLE_FX_LOOPED_EVOLUTION","i32,u32,f32,b->",a.exhaust,JET_THROTTLE,a.fxLevel,true) then
            a.fxUnavailable=true
            releaseStockHeadlight(a)
    clearExhaust(a,true)
            vise.log("Oppressor exhaust: throttle evolution unavailable; flight unchanged")
            return
        end
        a.fxThrottle=a.fxLevel
    end
end
local function setFanAngle(a,angle)
    return pcall(vise.native.call,"ENTITY::ATTACH_ENTITY_TO_ENTITY","h,h,i32,v3,v3,b,b,b,b,i32->",
        a.fan,a.obj,-1,0,.594,.062,0,angle,0,false,false,false,false,2)
end
local function updateFan(a,dt)
    if a.fanUnavailable or dt<=0 then return end
    if a.fan then
        if not a.fxEngineRunning then a.fanClock=0;return end
        a.fanClock=(a.fanClock or 0)+dt
        if a.fanClock<.041 then return end
        local step=math.min(a.fanClock,.085)
        a.fanClock=0
        local rate=a.flight and a.flight.boost>0 and 8.0 or 5.5
        a.fanPhase=((a.fanPhase or 0)+rate*step)%(2*math.pi)
        if not setFanAngle(a,a.fanPhase) then
            a.fanUnavailable=true
            vise.log("Oppressor: fan rotation unavailable; flight unchanged")
        end
        return
    end
    if not a.fanJob then
        if call("STREAMING::IS_MODEL_VALID","u64->b",FAN)~=true then
            a.fanUnavailable=true
            vise.log("Oppressor: separate fan model not registered")
            return
        end
        local p=xyz(coord(a.obj,0))
        if not p then return end
        local z=p[3]-18
        if findFan(p[1],p[2],z) then a.fanUnavailable=true;return end
        a.fanJob={x=p[1],y=p[2],z=z,time=0,poll=.12}
        call("STREAMING::REQUEST_MODEL","u64->",FAN)
    end
    local j=a.fanJob
    j.time=j.time+dt
    j.poll=j.poll+dt
    if j.time>8 then
        finishFanLoad(a,true);a.fanUnavailable=true
        vise.log("Oppressor: fan could not be loaded; flight unchanged")
        return
    end
    if j.poll<.10 then return end
    j.poll=0
    if not j.pending then
        if call("STREAMING::HAS_MODEL_LOADED","u64->b",FAN)~=true then return end
        j.pending=call("VISE::_CREATE_OBJECT","u64,v3,b->i32",FAN,j.x,j.y,j.z,false)==1
        return
    end
    local fan=findFan(j.x,j.y,j.z)
    if not fan or managedPart(fan) then return end
    a.fan=fan
    j.pending=false
    if not setFanAngle(a,0) then
        a.fanUnavailable=true;dropFan(fan);a.fan=nil
    else
        vise.log("Oppressor: separate intake fan attached")
    end
    finishFanLoad(a,false)
end

-- Offline Story Mode only. Uses the stock GTA VI Lazer missile.
-- No lock-on, targeting, inventory changes, or custom projectile simulation.
local ROCKET_WEAPON=0x45EAE10D
local INPUT_VEH_ATTACK=0xF4330038
local INPUT_ATTACK=0x07CE1E61

-- Aim through the gameplay camera's centre using GTA's own screen and LOS natives.
-- One sample per shot; the stock projectile is not steered after launch.
local function rocketCameraPoint(a)
    local cx,cy,cz=call("CAMERA::GET_GAMEPLAY_CAM_COORD","->v3")
    local pitch,roll,yaw=call("CAMERA::GET_GAMEPLAY_CAM_ROT","i32->v3",2)
    if not xyz(cx,cy,cz) or not xyz(pitch,roll,yaw) then return end
    local sx,sy=buffer.create(4),buffer.create(4)
    local best,dx,dy,dz=0.01,nil,nil,nil
    for _,k in ipairs({1,math.pi/180}) do
        local p,h=pitch*k,yaw*k
        local vx,vy,vz=-math.sin(h)*math.cos(p),math.cos(h)*math.cos(p),math.sin(p)
        if call("GRAPHICS::GET_SCREEN_COORD_FROM_WORLD_COORD","v3,buf,buf->b",
            cx+vx*30,cy+vy*30,cz+vz*30,sx,sy)==true then
            local err=(buffer.readf32(sx,0)-.5)^2+(buffer.readf32(sy,0)-.5)^2
            if err<best then best,dx,dy,dz=err,vx,vy,vz end
        end
    end
    if not dx then return end
    local reach=500.0
    local tx,ty,tz=cx+dx*reach,cy+dy*reach,cz+dz*reach
    local ray=call("SHAPETEST::START_EXPENSIVE_SYNCHRONOUS_SHAPE_TEST_LOS_PROBE",
        "v3,v3,i32,h,i32->i32",cx,cy,cz,tx,ty,tz,-1,a.veh,7)
    if type(ray)=="number" and ray>0 then
        local hit,pt,normal,entity=buffer.create(4),buffer.create(24),buffer.create(24),buffer.create(16)
        local result=call("SHAPETEST::GET_SHAPE_TEST_RESULT","i32,buf,buf,buf,buf,b->i32",ray,hit,pt,normal,entity,false)
        if result==2 and buffer.readu32(hit,0)~=0 then
            local bestError=.16
            for _,stride in ipairs({4,8}) do
                local hx,hy,hz=buffer.readf32(pt,0),buffer.readf32(pt,stride),buffer.readf32(pt,stride*2)
                local vx,vy,vz=hx-cx,hy-cy,hz-cz
                local dist=vx*dx+vy*dy+vz*dz
                local err=(vx-dist*dx)^2+(vy-dist*dy)^2+(vz-dist*dz)^2
                if dist>1 and dist<=reach+1 and err<bestError then
                    tx,ty,tz,bestError=hx,hy,hz,err
                end
            end
        end
    end
    return tx,ty,tz
end



local SCRIPT_GUN=0x3DB03763 -- stock GTA scripts use this SM-69 with the scripted shot native
local INPUT_OPEN_WHEEL_MENU=0xAC4BD4F1
local INPUT_LOOK_LR=0xA987235F
local wheelHUD=nil
local function wheelDisplayReady()
    local u=vise.ui
    return u and u.available and u.available() and u.draw_rect and u.draw_text and u.draw_line and u.viewport_size
end
local function gunForWheel(a)
    if a.wheelGunChecked then return a.wheelGun end
    a.wheelGunChecked=true
    for _,id in ipairs({SCRIPT_GUN}) do
        if id~=ROCKET_WEAPON and call("WEAPON::IS_WEAPON_VALID","u32->b",id)==true then
            a.wheelGun=id
            break
        end
    end
    return a.wheelGun
end
local function setOppressorWeapon(a,slot)
    local side=a.rockets and a.rockets.side or -1
    a.rockets=nil
    local id
    if slot=="gun" then id=gunForWheel(a)
    elseif slot=="missile" then id=ROCKET_WEAPON
    else return end
    if not id or call("WEAPON::IS_WEAPON_VALID","u32->b",id)~=true then
        vise.log("Oppressor wheel: "..slot.." unavailable; selected None")
        return
    end
    a.rockets={side=side,wait=.16,gun=slot=="gun",weapon=id}
    vise.log("Oppressor wheel: selected "..slot.." ("..tostring(id)..")")
end
local function currentWheelSlot(a)
    if not a.rockets then return "none" end
    return a.rockets.gun and "gun" or "missile"
end
local function updateOppressorWheel(a,dt)
    wheelHUD=nil
    if not a or not a.wheelRider then
        if a then a.rockets=nil; a.bikeWheel=nil end
        return false
    end
    if not wheelDisplayReady() then a.bikeWheel=nil; return false end
    local input=vise.input
    local key=input.is_key_down
    local pad=input.pad_is_down
    local rawQ=key(0x51)
    local rawPad=pad and pad("LB")
    local held=rawQ or rawPad
    call("PAD::DISABLE_CONTROL_ACTION","i32,u32,b->",0,INPUT_OPEN_WHEEL_MENU,false)
    if not held then
        if a.bikeWheel then
            local slot=a.bikeWheel.slot
            a.bikeWheel=nil
            if currentWheelSlot(a)~=slot then setOppressorWeapon(a,slot) end
            a.wheelFireRelease=true
            return true
        end
        return false
    end
    local w=a.bikeWheel or {slot=currentWheelSlot(a),x=0,y=0,quiet=0}
    a.bikeWheel=w
    if rawQ and key(0x84) then
        w.slot="gun"
    elseif rawQ and key(0x85) then
        w.slot="missile"
    elseif rawQ and key(0x86) then
        w.slot="none"
    elseif rawPad and not rawQ then
        local x=input.pad_axis and tonumber(input.pad_axis("RX")) or 0
        local y=input.pad_axis and tonumber(input.pad_axis("RY")) or 0
        if pad("DPAD_DOWN") or (y<-.35 and -y>=math.abs(x)) then w.slot="none"
        elseif pad("DPAD_LEFT") or x<-.35 then w.slot="gun"
        elseif pad("DPAD_RIGHT") or x>.35 then w.slot="missile" end
        w.x,w.y,w.quiet=0,0,0
        w.pitch,w.yaw=nil,nil
    else
        local lookUD=0xD2047988
        local function axis(id)
            local bound=tonumber(call("PAD::GET_CONTROL_NORMAL","i32,u32->f32",0,id)) or 0
            local unbound=tonumber(call("PAD::GET_CONTROL_UNBOUND_NORMAL","i32,u32->f32",0,id)) or 0
            return math.abs(unbound)>math.abs(bound) and unbound or bound
        end
        local mx,my=axis(INPUT_LOOK_LR),axis(lookUD)
        local pitch,roll,yaw=call("CAMERA::GET_GAMEPLAY_CAM_ROT","i32->v3",2)
        if xyz(pitch,roll,yaw) then
            if w.pitch and w.yaw and math.abs(mx)+math.abs(my)<.002 then
                local turn=(yaw-w.yaw+math.pi)%(2*math.pi)-math.pi
                local tilt=pitch-w.pitch
                if math.abs(turn)<.26 and math.abs(tilt)<.26 then mx,my=-turn*3,-tilt*3 end
            end
            w.pitch,w.yaw=pitch,yaw
        else
            w.pitch,w.yaw=nil,nil
        end
        if math.abs(mx)+math.abs(my)<.002 then
            w.quiet=w.quiet+dt
            if w.quiet>.12 then w.x,w.y=0,0 end
        else
            w.quiet=0
            w.x=math.clamp(w.x+mx,-.32,.32)
            w.y=math.clamp(w.y+my,-.32,.32)
            if w.y>.12 and w.y>=math.abs(w.x)*.9 then
                w.slot="none"; w.x,w.y=0,0
            elseif math.abs(w.x)>.12 and math.abs(w.x)>math.abs(w.y)*.9 then
                w.slot=w.x<0 and "gun" or "missile"; w.x,w.y=0,0
            elseif w.y<-.18 then
                w.x,w.y=0,0
            end
        end
    end
    wheelHUD={slot=w.slot,pad=rawPad==true and not rawQ,gunAvailable=gunForWheel(a)~=nil}
    return true
end
-- HUD only: three translucent cards around an unobstructed center.
local oppressorWheelArt=(function()
    local steel={.51,.54,.59}; local edge={.035,.030,.047}; local chrome={.87,.87,.83}
    local shade={.27,.24,.32}; local olive={.42,.43,.35}; local pink={.58,.42,.55}
    local function poly(out,color,p)
        local lo,hi=1000,-1000
        for i=2,#p,2 do lo=math.min(lo,p[i]);hi=math.max(hi,p[i]) end
        for y=math.floor(lo),math.ceil(hi)-1 do
            local row={}; local sy=y+.5
            local j=#p-1
            for i=1,#p,2 do
                local ax,ay,bx,by=p[j],p[j+1],p[i],p[i+1]
                if (ay<=sy and by>sy) or (by<=sy and ay>sy) then
                    row[#row+1]=ax+(bx-ax)*(sy-ay)/(by-ay)
                end
                j=i
            end
            table.sort(row)
            for i=1,#row-1,2 do out[#out+1]={row[i],y,row[i+1]-row[i],color} end
        end
    end
    local gun={}
    poly(gun,edge,{-68,2,-66,-8,-58,-8,-54,-12,-28,-12,-23,-10,-20,-12,-15,-12,-14,-6,3,-6,7,-8,32,-8,35,-6,65,-6,68,-4,68,5,63,6,57,6,55,10,14,10,11,12,-67,12})
    poly(gun,olive,{-66,3,-64,-6,-57,-6,-52,-10,-29,-10,-23,-8,-19,-10,-17,-10,-16,-4,-11,-4,-11,6,-65,6})
    poly(gun,steel,{-26,-3,65,-3,65,3,53,4,51,8,14,8,10,10,-28,10,-28,5})
    poly(gun,chrome,{-65,-3,-57,-4,-50,-9,-30,-9,-27,-7,-51,-7,-56,-3,-65,-1})
    poly(gun,chrome,{-11,-4,4,-4,8,-6,31,-6,35,-4,65,-4,65,-2,-11,-2})
    poly(gun,pink,{-65,8,-29,8,-25,7,54,6,54,8,13,9,9,10,-65,10})
    poly(gun,shade,{-61,3,-25,3,-25,7,-61,7})
    for n=10,28,6 do poly(gun,edge,{n,-4,n+3,-4,n+3,0,n,0}) end
    local missile={}
    poly(missile,edge,{-63,-4,-62,-16,-40,-16,-29,-6,21,-6,25,-4,21,-13,26,-13,41,-7,54,-7,64,-4,67,0,67,4,62,8,48,10,34,10,24,15,18,15,21,9,-29,9,-39,18,-63,18,-63,8,-66,7,-66,-4})
    poly(missile,olive,{-61,-14,-41,-14,-30,-5,-59,-5})
    poly(missile,pink,{-61,8,-31,8,-40,16,-61,16})
    poly(missile,steel,{-64,-3,36,-3,43,-5,54,-5,62,-2,65,1,64,5,60,6,47,8,34,7,-64,7})
    poly(missile,shade,{-64,2,35,2,45,0,65,0,64,4,60,6,47,8,34,7,-64,7})
    poly(missile,chrome,{-63,-3,37,-3,43,-5,54,-5,61,-3,48,-3,40,0,-63,0})
    poly(missile,chrome,{24,7,34,7,48,7,34,10,21,13})
    poly(missile,steel,{24,-11,38,-6,49,-5,36,-4})
    for _,n in ipairs({-57,-45,-20,1,20}) do poly(missile,steel,{n,-3,n+1,-3,n+1,6,n,6}) end
    return {gun=gun,missile=missile}
end)()
local oppressorWheelLetters={
    A={{0,7,2,0,4,7},{.85,4.3,3.15,4.3}}, D={{0,7,0,0,2.7,0,4,1.4,4,5.6,2.7,7,0,7}},
    E={{4,0,0,0,0,7,4,7},{0,3.5,3.2,3.5}}, G={{4,1,3.1,0,1,0,0,1,0,6,1,7,3,7,4,6,4,3.8,2.3,3.8}},
    I={{2,0,2,7}}, L={{0,0,0,7,4,7}}, M={{0,7,0,0,2,3.7,4,0,4,7}}, N={{0,7,0,0,4,7,4,0}},
    R={{0,7,0,0,3,0,4,1,4,2.5,3,3.5,0,3.5},{2.15,3.5,4,7}},
    S={{4,1,3,0,1,0,0,1,0,2.5,1,3.5,3,3.5,4,4.5,4,6,3,7,1,7,0,6}},
    U={{0,0,0,6,1,7,3,7,4,6,4,0}}
}
local function drawOppressorWheel()
    local h=wheelHUD
    if not h then return end
    local ui=vise.ui
    local w,b=ui.viewport_size()
    if type(w)~="number" or type(b)~="number" or w<300 or b<300 then return end
    local cx,cy=w*.5,b*.48
    local r=(math.min(w,b)*.166-4)/1.325
    local tw,th=r*.65,r*.414
    local line,rect=ui.draw_line,ui.draw_rect
    -- No filled center, full-screen tint or opaque disc: the game stays visible between the cards.
    local function ring(x,y,radius,count,rr,g,bl,a,width)
        for i=0,count-1 do
            local p,q=i*math.pi*2/count,(i+1)*math.pi*2/count
            line(x+math.cos(p)*radius,y+math.sin(p)*radius,x+math.cos(q)*radius,y+math.sin(q)*radius,rr,g,bl,a,width)
        end
    end
    ring(cx,cy,r,84,.12,.16,.22,.40,math.max(1,r*.004))
    local function card(slot,x,y)
        local l,t=x-tw/2,y-th/2
        local selected=h.slot==slot
        rect(l+2,t+4,tw,th,.04,.04,.065,.13,0)
        rect(l,t,tw,th,.70,.73,.78,selected and .23 or .15,0)
        local sw=math.max(1,r*(selected and .011 or .004))
        if selected then
            for j=0,10 do
                local inset=sw+(j*j)*tw*.0018
                rect(l+inset,t+sw+j*th*.023,tw-2*inset,th*.025,.98,.35,.62,.31*(1-j/11)^2,0)
            end
        end
        local rr,g,bl,a=.16,.19,.24,.44
        if selected then rr,g,bl,a=1,.98,.99,.96 end
        rect(l,t,tw,sw,rr,g,bl,a,0);rect(l,t+th-sw,tw,sw,rr,g,bl,a,0)
        rect(l,t,sw,th,rr,g,bl,a,0);rect(l+tw-sw,t,sw,th,rr,g,bl,a,0)
        local alpha=(slot=="gun" and not h.gunAvailable) and .42 or .98
        local s=tw/223
        if slot=="none" then
            local rad=s*20
            ring(x,y+1.7*s,rad,28,.035,.029,.04,.85,s*7.2)
            ring(x,y,rad,28,.025,.026,.032,.99,s*8.3)
            ring(x,y,rad,28,.56,.55,.58,.98,s*5.3)
            ring(x,y-.45*s,rad,28,.83,.81,.82,.60,s*1.05)
            local q=rad*.70
            line(x-q,y-q,x+q,y+q,.027,.025,.037,1,s*8)
            line(x-q,y-q,x+q,y+q,.56,.54,.57,1,s*5)
            line(x-q,y-q-s,x+q,y+q-s,.80,.78,.80,.66,s*1.2)
        else
            for _,v in ipairs(oppressorWheelArt[slot]) do
                local c=v[4]
                rect(x+v[1]*s,y+v[2]*s,v[3]*s,s+.20,c[1],c[2],c[3],alpha,0)
            end
        end
    end
    card("gun",cx-r,cy)
    card("missile",cx+r,cy)
    card("none",cx,cy+r)
    local title=h.slot=="gun" and "GUNS" or h.slot=="missile" and "MISSILES" or "UNARMED"
    local scale=math.max(.85,r*.0115)
    local x0=cx-(#title*5.55-1.55)*scale/2
    local y0=cy-3.5*scale
    for pass=1,2 do
        for i=1,#title do
            local gx=x0+(i-1)*5.55*scale
            for _,stroke in ipairs(oppressorWheelLetters[title:sub(i,i)]) do
                for j=1,#stroke-2,2 do
                    local c=pass==1 and .035 or .99
                    line(gx+stroke[j]*scale,y0+stroke[j+1]*scale,gx+stroke[j+2]*scale,y0+stroke[j+3]*scale,
                        c,c,c,pass==1 and .96 or 1,scale*(pass==1 and 1.58 or .83))
                end
            end
        end
    end
end
local hyperAssetDir="hyper-hud/"
local function hyperHUDNow()
    if vise.perf and type(vise.perf.now_ms)=="function" then return vise.perf.now_ms()*.001 end
    return os.clock()
end
local hyperHUDTimer,hyperHUDProgress=nil,nil
local function sampleHyperHUD(a)
    if not (a and a.flight and a.flightInput and a.wheelRider)
      or call("CAMERA::IS_GAMEPLAY_CAM_RENDERING","->b")~=true
      or call("CAMERA::IS_SCREEN_FADED_IN","->b")~=true then
        hyperHUDTimer,hyperHUDProgress=nil,nil
        return nil
    end
    local phone=vise.gameui and vise.gameui.phone
    if phone and type(phone.screen_state)=="function" then
        local ok,state=pcall(phone.screen_state)
        if ok and type(state)=="table" and (state.home_active==true or state.native_overlay_busy==true
          or (state.focused_app_kind and state.focused_app_kind~="none")) then
            hyperHUDTimer,hyperHUDProgress=nil,nil
            return nil
        end
    end
    -- Use advancing game time for paused frontend screens, and expire the
    -- snapshot if the game stops running script ticks while still rendering.
    local gameTimer=call("MISC::GET_GAME_TIMER","->i32")
    local now=hyperHUDNow()
    if type(gameTimer)=="number" then
        if hyperHUDTimer~=nil and gameTimer~=hyperHUDTimer then hyperHUDProgress=now end
        hyperHUDTimer=gameTimer
        if not hyperHUDProgress or now-hyperHUDProgress>.16 then return nil end
    else
        hyperHUDTimer,hyperHUDProgress=nil,nil
    end
    return {on=a.hyper==true,stamp=now}
end
local function drawHyperHUD()
    if not hyperHUD or hyperHUDNow()-hyperHUD.stamp>.16 then return end
    local ui=vise.ui
    local sw,sh=ui.viewport_size()
    if type(sw)~="number" or type(sh)~="number" or sw<300 or sh<300 then return end
    local width=math.min(sw*.172,sh*.267)
    local height=width*203/960
    local left=math.max(sw*.021,(sw-sh*16/9)*.043)
    local top=sh*.79-height
    local file=hyperHUD.on and "hyper-hud-compact-on.png" or "hyper-hud-compact-off.png"
    if type(ui.draw_image)=="function" then
        local ok,drawn=pcall(ui.draw_image,hyperAssetDir..file,left,top,width,height,1,1,1,1)
        if ok and drawn~=false then return end
    end
    ui.draw_rect(left,top,width,height,.045,.018,.07,.94,6)
    ui.draw_text(left+width*.045,top+height*.20,"HYPER MODE",1,.08,.72,1)
    ui.draw_text(left+width*.67,top+height*.20,hyperHUD.on and "ON" or "OFF",1,.85,.99,1)
end
if vise.ui and vise.ui.on_hud then
    vise.ui.on_hud(function() drawOppressorWheel(); drawHyperHUD() end)
end
local function oppressorAttackInput(a)
    local mouse=vise.input.is_key_down(0x01)==true
    local mouseEdge=mouse and not a.mouseAttackDown
    a.mouseAttackDown=mouse
    local controller=call("PAD::IS_USING_KEYBOARD_AND_MOUSE","i32->b",0)==false
    local held=mouse or (controller and (call("PAD::IS_CONTROL_PRESSED","i32,u32->b",0,INPUT_VEH_ATTACK)==true
        or call("PAD::IS_CONTROL_PRESSED","i32,u32->b",0,INPUT_ATTACK)==true))
    local edge=mouseEdge or (controller and (call("PAD::IS_CONTROL_JUST_PRESSED","i32,u32->b",0,INPUT_VEH_ATTACK)==true
        or call("PAD::IS_CONTROL_JUST_PRESSED","i32,u32->b",0,INPUT_ATTACK)==true))
    return held,edge
end
local function updateRockets(a,dt,menu,commandChord)
    local held,edge=oppressorAttackInput(a)
    local r=a.rockets
    if not r or not a.rocketRider then return end
    r.wait=math.max(0,r.wait-dt)
    if menu or commandChord then return end
    if a.wheelFireRelease then
        if held then return end
        a.wheelFireRelease=false
    end
    if r.wait>0 then return end
    local fire=edge or held
    if not fire then return end
    local launchOffset=r.gun and 1.48 or 3.073
    local launchHeight=r.gun and .36 or .26
    local x,y,z=call("ENTITY::GET_OFFSET_FROM_ENTITY_IN_WORLD_COORDS","h,v3->v3",a.obj,r.side*.23,launchOffset,launchHeight)
    local tx,ty,tz=rocketCameraPoint(a)
    if not xyz(x,y,z) or not xyz(tx,ty,tz) then return end
    local fx,fy,fz=call("ENTITY::GET_OFFSET_FROM_ENTITY_IN_WORLD_COORDS","h,v3->v3",a.obj,r.side*.23,launchOffset+1.0,launchHeight)
    if not xyz(fx,fy,fz) then return end
    local vx,vy,vz=tx-x,ty-y,tz-z
    if vx*(fx-x)+vy*(fy-y)+vz*(fz-z)<1.25 then return end
    local ok,result=pcall(vise.native.call,"MISC::SHOOT_SINGLE_BULLET_BETWEEN_COORDS",
        "v3,v3,i32,b,u32,h,b,f32,b->",x,y,z,tx,ty,tz,r.gun and 25 or 90,true,r.weapon,a.rocketRider,r.gun,-1.0,true)
    if not ok or result==false then
        a.rockets=nil
        vise.log("Oppressor wheel: GTA rejected scripted fire; weapons disabled")
        return
    end
    r.side=-r.side
    if r.gun and not r.fireLogged then
        vise.log("Oppressor Guns: submitted stock SM-69 shot")
        r.fireLogged=true
    end
    r.wait=r.gun and .12 or .32
end

-- Take the rising edge of a trigger + D-pad chord, only while eligible to spawn.
local spawnPad={latched=false}
local function padSpawnRequest(input,state)
    local was=state.latched
    state.latched=bindings.padDown(input,1,was)
    return state.latched and not was
end
local function bikeReady(a)
    return modelIs(a.veh,BIKE) and modelIs(a.obj,BODY)
       and call("ENTITY::IS_ENTITY_ATTACHED_TO_ENTITY","h,h->b",a.obj,a.veh)==true
end
local function focusBike(a)
    if active==a then return end
    if active then
        stopFlight(active,"rider changed bikes")
        clearExhaust(active,true)
        active.fxWait=nil
        stopJetAudio(active)
        if active.fanJob and active.fanJob.pending then
            finishFanLoad(active,true)
        elseif active.fanJob then
            finishFanLoad(active,false)
        end
        active.hyper=false
        active.bikeWheel=nil
        active.rockets=nil
    end
    active=a
    wheelHUD=nil
    hyperHUDTimer,hyperHUDProgress=nil,nil
end

local paintNames={"Graphite","Red","Blue","Pink","Green","Purple","Orange","White",
    "Yellow","Sky Blue","Teal","Lime","Indigo","Bronze","Plum","Silver"}
local rainbowOrder={1,6,8,11,4,10,9,2,12,5,14,3,13,15,7,0}
local paintClock=0
local rainbowInterval=.40
local paintBag={}
local lastPaint=nil
local function applyPaint(a,row,quiet)
    if not pcall(vise.native.call,"OBJECT::SET_OBJECT_TINT_INDEX","h,i32->",a.obj,row) then
        vise.log("Oppressor paint: tint call unavailable")
        return
    end
    local actual=call("OBJECT::GET_OBJECT_TINT_INDEX","h->i32",a.obj)
    if type(actual)=="number" and actual>=0 and actual<#paintNames and actual%1==0 then
        a.paintRow=actual
    else
        a.paintRow=row
    end
    if quiet then return end
    if actual==row then
        vise.log("Oppressor paint index: "..paintNames[row+1].." ("..row..")")
    else
        vise.log("Oppressor paint: requested row "..row.."; readback "..tostring(actual))
    end
end
local function paintBody(a)
    if #paintBag==0 then
        for i=0,#paintNames-1 do paintBag[#paintBag+1]=i end
        for i=#paintBag,2,-1 do
            local j=math.random(i)
            paintBag[i],paintBag[j]=paintBag[j],paintBag[i]
        end
        if paintBag[#paintBag]==lastPaint then
            paintBag[#paintBag],paintBag[1]=paintBag[1],paintBag[#paintBag]
        end
    end
    local row=table.remove(paintBag)
    lastPaint=row
    applyPaint(a,row)
end

local plusHeld,minusHeld,bracketHeld=false,false,false
local function samplePaintKeys(input)
    local key=input.is_key_down
    local allowKeyboard=not (key(0x11) or key(0x12))
    local topPlus=bindings.key[2]==0xBB and key(0xBB)==true
    local plus=(allowKeyboard and (key(bindings.key[2])==true or (bindings.key[2]==0xBB and key(0x6B)==true)))
        or bindings.padDown(input,2,false)
    local minus=(allowKeyboard and (key(bindings.key[3])==true or (bindings.key[3]==0xBD and key(0x6D)==true)))
        or bindings.padDown(input,3,false)
    local direction=0
    if plus and not plusHeld and not minus then direction=1 end
    if minus and not minusHeld and not plus then direction=-1 end
    plusHeld,minusHeld=plus,minus
    local bracket=(allowKeyboard and key(bindings.key[4])==true) or bindings.padDown(input,4,false)
    local bracketTap=bracket and not bracketHeld
    bracketHeld=bracket
    return direction,topPlus,bracketTap
end
local function paintRider(a,ped)
    return a and exists(ped)
      and call("VEHICLE::GET_PED_IN_VEHICLE_SEAT","h,i32,b->h",a.veh,-1,false)==ped
      and call("PED::IS_PED_SITTING_IN_VEHICLE","h,h->b",ped,a.veh)==true
      and call("CAMERA::IS_GAMEPLAY_CAM_RENDERING","->b")==true
      and call("CAMERA::IS_SCREEN_FADED_IN","->b")==true
      and not vise.input.is_key_down(0x1b)
end
local function cyclePaint(a,ped,direction,bracketTap)
    if (direction==0 and not bracketTap) or not paintRider(a,ped) then return end
    local prior=a.solidPaint or a.paintRow or 0
    if bracketTap and not a.rainbowStep then
        a.solidPaint=prior
        a.rainbowStep=1
        a.rainbowNext=paintClock+rainbowInterval
        applyPaint(a,rainbowOrder[1],true)
        vise.log("Oppressor paint: Rainbow mode on")
        return
    end
    a.rainbowStep=nil
    a.rainbowNext=nil
    a.solidPaint=nil
    applyPaint(a,(prior+direction)%#paintNames)
end


local function updateRainbow(a)
    if not a.rainbowStep or paintClock<a.rainbowNext then return end
    a.rainbowStep=a.rainbowStep%#rainbowOrder+1
    a.rainbowNext=paintClock+rainbowInterval
    applyPaint(a,rainbowOrder[a.rainbowStep],true)
end

-- Fictional Story Mode vehicle recall. Uses only local in-game movement.
local summon, summonHeld=nil,false
local function summonFree(a)
    return a and byVehicle[a.veh]==a and bikeReady(a)
      and call("ENTITY::IS_ENTITY_IN_WATER","h->b",a.veh)==false
      and not exists(call("VEHICLE::GET_PED_IN_VEHICLE_SEAT","h,i32,b->h",a.veh,-1,false))
      and not exists(call("VEHICLE::GET_PED_IN_VEHICLE_SEAT","h,i32,b->h",a.veh,0,false))
end
local function summonPlayer(ped)
    return exists(ped) and not exists(call("PED::GET_VEHICLE_PED_IS_USING","h,b->h",ped,false))
      and call("PED::IS_PED_DEAD_OR_DYING","h,b->b",ped,true)==false
      and call("CAMERA::IS_GAMEPLAY_CAM_RENDERING","->b")==true
      and call("CAMERA::IS_SCREEN_FADED_IN","->b")==true
end
local function stopSummon(reason,brake)
    local q=summon
    summon=nil
    if not q then return end
    q.bike.summoning=nil
    if q.forcedFreeze and modelIs(q.bike.veh,BIKE) then
        flightNative("ENTITY::FREEZE_ENTITY_POSITION","h,b->",q.bike.veh,false)
        flightNative("PHYSICS::ACTIVATE_PHYSICS","h->",q.bike.veh)
    end
    if q.keepEngine and modelIs(q.bike.veh,BIKE) then
        flightNative("VEHICLE::SET_VEHICLE_KEEP_ENGINE_ON_WHEN_ABANDONED","h,b->",q.bike.veh,false)
    end
    if brake and q.moved and summonFree(q.bike) then
        flightNative("ENTITY::SET_ENTITY_VELOCITY","h,v3->",q.bike.veh,0,0,0)
    end
    vise.log("Oppressor summon: "..reason)
end
local function summitGround(x,y,z,out)
    if call("MISC::GET_GROUND_Z_AND_NORMAL_FOR_3D_COORD","v3,buf,u64->b",x,y,z,out,0)~=true then return end
    local g=buffer.readf32(out,0)
    if g==g and math.abs(g-z)<30 then return g end
end
local function wakeSummonPhysics(q,x,y,z)
    if q.wakeNext and q.t<q.wakeNext then return end
    q.wakeNext=q.t+.65
    local h=q.bike.veh
    call("STREAMING::REQUEST_COLLISION_AT_COORD","v3->",x,y,z)
    call("STREAMING::REQUEST_ADDITIONAL_COLLISION_AT_COORD","v3->",x,y,z)
    flightNative("PHYSICS::ACTIVATE_PHYSICS","h->",h)
end
local function enableSummonMotion(q,x,y,z)
    if q.enableNext and q.t<q.enableNext then return end
    q.enableNext=q.t+1.25
    local h=q.bike.veh
    if call("ENTITY::IS_ENTITY_WAITING_FOR_WORLD_COLLISION","h->b",h)~=false then return end
    -- Only the tracked donor; do not move it or change the player's streaming focus.
    flightNative("ENTITY::SET_ENTITY_DYNAMIC","h,b->",h,true)
    flightNative("ENTITY::FREEZE_ENTITY_POSITION","h,b->",h,false)
    wakeSummonPhysics(q,x,y,z)
end
local function startSummon(ped)
    if not summonPlayer(ped) then return end
    local px,py,pz=coord(ped,0)
    if not px then return end
    local closest,best=nil,math.huge
    for _,a in ipairs(parked) do
        if summonFree(a) then
            local x,y,z=coord(a.veh,0)
            if x then
                local distance=(px-x)^2+(py-y)^2+(pz-z)^2
                if distance<best then closest,best=a,distance end
            end
        end
    end
    if not closest then vise.log("Oppressor summon: no tracked, loaded, unoccupied bike");return end
    local v=xyz(call("ENTITY::GET_ENTITY_VELOCITY","h->v3",closest.veh))
    if not v or v[1]^2+v[2]^2+v[3]^2>4^2 then
        vise.log("Oppressor summon: wait for the bike to stop");return
    end
    closest.summoning=true
    summon={bike=closest,ped=ped,t=0,wait=0,check=0,validUntil=0,deadline=math.max(44,36+math.sqrt(best)/5),ground=buffer.create(4),
        hit=buffer.create(4),dest=buffer.create(24),normal=buffer.create(24),entity=buffer.create(16)}
    summon.keepEngine=flightNative("VEHICLE::SET_VEHICLE_KEEP_ENGINE_ON_WHEN_ABANDONED","h,b->",closest.veh,true)
    setEngine(closest.veh,true)
    summon.ignitionKick=.28
    local bx,by,bz=coord(closest.veh,0)
    if bx then wakeSummonPhysics(summon,bx,by,bz) end
    vise.log("Oppressor summon: approaching from "..math.floor(math.sqrt(best)+.5).." m")
end

local function summonPhase(q,phase)
    q.phase=phase
    q.probe=nil
    q.validUntil=0
    q.check=q.t
    q.wait=0
end
local function summitApproachPoint(x,y,px,py)
    local dx,dy=x-px,y-py
    local norm=math.sqrt(dx*dx+dy*dy)
    if norm<.1 then return px+3.35,py end
    return px+dx/norm*3.35,py+dy/norm*3.35
end
local function beginSteppedRecall(q,reason)
    if q.stepped then return end
    q.stepped=true
    q.stepSpeed=0
    q.stepVertical=0
    flightNative("ENTITY::SET_ENTITY_VELOCITY","h,v3->",q.bike.veh,0,0,0)
    q.forcedFreeze=flightNative("ENTITY::FREEZE_ENTITY_POSITION","h,b->",q.bike.veh,true)
    vise.log("Oppressor summon: using incremental movement ("..reason..")")
end
local function updateSummon(dt,ped)
    local q=summon
    if not q or dt<=0 then return end
    local a=q.bike
    q.t=q.t+dt
    if q.t>q.deadline then stopSummon("timed out during "..tostring(q.phase),true);return end
    if q.ped~=ped or not exists(ped) or call("PED::IS_PED_DEAD_OR_DYING","h,b->b",ped,true)==true
      or exists(call("PED::GET_VEHICLE_PED_IS_USING","h,b->h",ped,false)) then
        stopSummon("player is no longer on foot",true);return
    end
    if call("CAMERA::IS_SCREEN_FADED_IN","->b")~=true then
        stopSummon("gameplay screen faded",true);return
    end
    -- Brief loss of the donor/body while the world streams should not erase the request.
    if not summonFree(a) then
        if modelIs(a.veh,BIKE) and (exists(call("VEHICLE::GET_PED_IN_VEHICLE_SEAT","h,i32,b->h",a.veh,-1,false))
          or exists(call("VEHICLE::GET_PED_IN_VEHICLE_SEAT","h,i32,b->h",a.veh,0,false))) then
            stopSummon("bike is occupied",false);return
        end
        q.unready=(q.unready or 0)+dt
        q.validUntil=0
        if q.unready>8 then stopSummon("bike not loaded or unavailable",false) end
        return
    end
    q.unready=0
    local x,y,z=coord(a.veh,0)
    local px,py,pz=coord(ped,0)
    local v=xyz(call("ENTITY::GET_ENTITY_VELOCITY","h->v3",a.veh))
    if not x or not px or not v then stopSummon("bike position unavailable",true);return end
    local distance=math.sqrt((px-x)^2+(py-y)^2)
    if math.abs(z-pz)>32 then stopSummon("height difference is too large for recall",true);return end
    local speedNow=q.stepped and q.stepSpeed or math.sqrt(v[1]^2+v[2]^2)
    local verticalNow=q.stepped and q.stepVertical or v[3]
    if call("ENTITY::IS_ENTITY_WAITING_FOR_WORLD_COLLISION","h->b",a.veh)==true then
        q.collisionWait=(q.collisionWait or 0)+dt
        q.validUntil=0
        wakeSummonPhysics(q,x,y,z)
        if not q.collisionLogged then
            q.collisionLogged=true
            vise.log("Oppressor summon: waiting for local collision around the bike")
        end
        if q.collisionWait>8 then stopSummon("terrain around bike did not load",true) end
        return
    end
    q.collisionWait=0
    q.collisionLogged=nil
    -- Start remotely even for an empty bike. Verify and re-try when GTA drops ignition.
    if not q.ignitionPoll or q.t>=q.ignitionPoll then
        q.ignitionPoll=q.t+.10
        local wasRunning=q.engineOK
        q.engineOK=engineRunning(a.veh)==true
        if q.engineOK and not wasRunning then
            vise.log("Oppressor summon: remote ignition confirmed")
        end
    end
    if q.stepped and not q.engineOK and q.t>=q.ignitionKick then
        setEngine(a.veh,true)
        q.ignitionKick=q.t+.65
    end
    if not q.engineOK and not q.stepped then
        if not q.ignitionWait then
            q.ignitionWait=q.t
            vise.log("Oppressor summon: waiting for remote ignition")
        end
        q.validUntil=0
        q.probe=nil
        if q.t>=q.ignitionKick then
            q.keepEngine=flightNative("VEHICLE::SET_VEHICLE_KEEP_ENGINE_ON_WHEN_ABANDONED","h,b->",a.veh,true) or q.keepEngine
            setEngine(a.veh,true)
            q.ignitionKick=q.t+.28
        end
        if q.moved then
            flightNative("ENTITY::SET_ENTITY_VELOCITY","h,v3->",a.veh,
                towards(v[1],0,9*dt),towards(v[2],0,9*dt),towards(v[3],0,12*dt))
        end
        if q.t-q.ignitionWait<1.25 then return end
        beginSteppedRecall(q,"engine unavailable")
    end
    q.ignitionWait=nil
    if not q.motionPrepared and not q.stepped then
        enableSummonMotion(q,x,y,z)
        q.motionPrepared=true
    end
    if not q.phase then
        q.anchorX,q.anchorY=x,y
        summonPhase(q,"align")
    end

    local tx,ty,targetZ,speedCap
    if q.phase=="align" then
        tx,ty=q.anchorX,q.anchorY
        local floor=summitGround(x,y,z+3,q.ground)
        if not floor then
            local agl=call("ENTITY::GET_ENTITY_HEIGHT_ABOVE_GROUND","h,b->f32",a.veh,true)
            if type(agl)=="number" and agl==agl and agl>=.03 and agl<5 then floor=z-agl end
        end
        if floor then targetZ=math.max(pz,floor+.72) end
        if targetZ and math.abs(z-targetZ)<.42 and math.abs(verticalNow)<.9 then
            summonPhase(q,"climb")
        end
        speedCap=0
    end
    if q.phase=="climb" then
        tx,ty=q.anchorX,q.anchorY
        targetZ=pz+6
        speedCap=0
        if math.abs(z-targetZ)<.35 and math.abs(verticalNow)<.8 then
            q.approachX,q.approachY=summitApproachPoint(x,y,px,py)
            q.approachPlayerX,q.approachPlayerY=px,py
            q.faceUntil=q.t+2.4
            summonPhase(q,"face")
        end
    end
    if q.phase=="face" then
        tx,ty=x,y
        speedCap=0
        targetZ=pz+6
        local dx,dy=q.approachX-x,q.approachY-y
        local forwardX,forwardY=call("ENTITY::GET_OFFSET_FROM_ENTITY_IN_WORLD_COORDS","h,v3->v3",a.veh,0,1,0)
        local aligned=dx*dx+dy*dy<.4^2
        if type(forwardX)=="number" and type(forwardY)=="number" and not aligned then
            local yaw=math.atan2(x-forwardX,forwardY-y)
            local target=math.atan2(-dx,dy)
            local turn=(target-yaw+math.pi)%(2*math.pi)-math.pi
            aligned=math.abs(turn)<.08
            if not aligned and q.t<q.faceUntil then
                flightNative("ENTITY::SET_ENTITY_ROTATION","h,v3,i32,b->",a.veh,0,0,
                    yaw+math.clamp(turn,-2.0*dt,2.0*dt),2,true)
            end
        end
        if aligned or q.t>=q.faceUntil then
            summonPhase(q,"travel")
            vise.log("Oppressor summon: flying to approach point")
        end
    end
    if q.phase=="travel" then
        -- Keep one world-space destination unless the player actually moves away.
        if (px-q.approachPlayerX)^2+(py-q.approachPlayerY)^2>3.0^2 then
            q.approachX,q.approachY=summitApproachPoint(x,y,px,py)
            q.approachPlayerX,q.approachPlayerY=px,py
            q.faceUntil=q.t+2.4
            summonPhase(q,"face")
            return
        end
        tx,ty=q.approachX,q.approachY
        targetZ=pz+6
        speedCap=9
        if (x-tx)^2+(y-ty)^2<.48^2 and speedNow<.9 and math.abs(z-targetZ)<.75 then
            q.landX,q.landY=tx,ty
            q.landPlayerX,q.landPlayerY=px,py
            summonPhase(q,"descend")
            vise.log("Oppressor summon: descending beside player")
        end
    end
    if q.phase=="descend" then
        if (q.landPlayerX-px)^2+(q.landPlayerY-py)^2>2.1^2 or distance<2.2 then
            q.anchorX,q.anchorY=x,y
            summonPhase(q,"climb")
            return
        end
        tx,ty=q.landX,q.landY
        speedCap=.8
        local floor=summitGround(tx,ty,pz+3,q.ground)
        if floor and math.abs(floor-pz)<2.3 then targetZ=floor+.70 end
    end
    if q.phase=="settle" then
        tx,ty=q.landX,q.landY
        speedCap=0
        local floor=summitGround(tx,ty,z+2,q.ground)
        if floor and distance>=2.2 then targetZ=floor+.70 end
    end
    if (q.phase=="descend" or q.phase=="settle") and targetZ
      and math.abs(z-targetZ)<.18 and math.abs(verticalNow)<.6 and speedNow<.5 then
        stopSummon(q.phase=="descend" and "arrived" or "stopped and landed",true)
        return
    end

    local dx,dy=tx-x,ty-y
    local planar=math.sqrt(dx*dx+dy*dy)
    local ux,uy=dx/math.max(.001,planar),dy/math.max(.001,planar)
    local speed=math.min(speedCap, math.sqrt(8*math.max(0,planar-.15)))
    if q.phase=="travel" and math.abs(z-targetZ)>1.2 then speed=0 end
    -- Keep no more than one pending in-game clearance test.
    if q.probe then
        local result=call("SHAPETEST::GET_SHAPE_TEST_RESULT","i32,buf,buf,buf,buf,b->i32",
            q.probe,q.hit,q.dest,q.normal,q.entity,false)
        if result==2 then
            q.validUntil=buffer.readu32(q.hit,0)==0 and q.t+.22 or 0
            q.probe=nil
        elseif result~=1 or q.t-q.sent>.24 then
            q.probe=nil;q.validUntil=0
        end
    end
    if not q.probe and q.t>=q.check and targetZ then
        q.check=q.t+.11
        local look=(q.phase=="travel" and speed>0) and math.min(planar,math.max(3,speedNow^2/16+speedNow*.3+1.35)) or 0
        local lookZ=math.clamp(targetZ-z,-3.2,4.5)
        local testZ=z+lookZ+.72
        if math.abs(lookZ)<.12 and look<.2 then testZ=z+.88 end
        local probe=call("SHAPETEST::START_SHAPE_TEST_CAPSULE","v3,v3,f32,i32,h,i32->i32",
            x,y,z+.72,x+ux*look,y+uy*look,testZ,.55,31,a.veh,7)
        if type(probe)=="number" and probe>0 then
            q.probe=probe;q.sent=q.t
        else
            q.validUntil=0
        end
    end
    local clear=q.validUntil>q.t and targetZ~=nil
    if not clear then
        speed=0
        q.wait=q.wait+dt
        if q.wait>.5 then wakeSummonPhysics(q,x,y,z) end
        if q.wait>1.0 and not q.clearanceLogged then
            q.clearanceLogged=true
            vise.log("Oppressor summon: waiting in "..q.phase..(targetZ and " for a clear path" or " for ground height"))
        end
        if q.wait>2.8 then
            if q.phase~="settle" and q.moved and distance>3 then
                q.landX,q.landY=x,y
                summonPhase(q,"settle")
            else
                stopSummon("route blocked or landing area unavailable",true)
            end
            return
        end
    else
        q.wait=0
        q.clearanceLogged=nil
    end
    -- A script velocity can be accepted while a distant physics instance is still asleep.
    if not q.stepped and clear and (speed>.7 or math.abs(targetZ-z)>.35) then
        if not q.progress or (x-q.progress[1])^2+(y-q.progress[2])^2+(z-q.progress[3])^2>.16^2 then
            q.progress={x,y,z,q.t}
        elseif q.t-q.progress[4]>.65 then
            enableSummonMotion(q,x,y,z)
            wakeSummonPhysics(q,x,y,z)
            if not q.stallLogged then
                q.stallLogged=true
                vise.log("Oppressor summon: ignition is on; waiting for physics movement in "..q.phase.." (physics="..tostring(call("ENTITY::DOES_ENTITY_HAVE_PHYSICS","h->b",a.veh))..")")
            end
            if q.t-q.progress[4]>1.20 then beginSteppedRecall(q,"physics stalled") end
        end
    else
        q.progress=nil
        q.stallLogged=nil
    end
    local ax,ay=ux*speed-v[1],uy*speed-v[2]
    local delta=math.sqrt(ax*ax+ay*ay)
    local scale=math.min(1,(speed>0 and 4 or 9)*dt/math.max(.001,delta))
    local goalZ=clear and math.clamp((targetZ-z)*3.5,-3.0,4.1) or 0
    if q.stepped then
        if not clear then
            q.stepSpeed=0;q.stepVertical=0;q.lastStep=nil;q.rejected=0
            return
        end
        local step=math.min(dt,.055)
        local prior=q.lastStep
        if prior and (x-prior[1])^2+(y-prior[2])^2+(z-prior[3])^2<.006^2 then
            q.rejected=(q.rejected or 0)+dt
            if q.rejected>.9 then stopSummon("game rejected incremental movement",true);return end
        else
            q.rejected=0
        end
        q.stepSpeed=towards(q.stepSpeed,math.min(speed,7),6*step)
        q.stepVertical=towards(q.stepVertical,goalZ,13*step)
        local hop=math.min(planar,q.stepSpeed*step,.36)
        local dz=q.stepVertical*step
        if math.abs(dz)>math.abs(targetZ-z) then dz=targetZ-z end
        if hop^2+dz^2>.007^2 then
            q.lastStep={x,y,z}
            if not flightNative("ENTITY::SET_ENTITY_COORDS_NO_OFFSET","h,v3,b,b,b,f32->",
                a.veh,x+ux*hop,y+uy*hop,z+dz,false,false,false,0.0) then
                stopSummon("incremental movement unavailable",true);return
            end
            q.moved=true
        else
            q.lastStep=nil
        end
        return
    end
    if not clear and not q.moved then return end
    if not flightNative("ENTITY::SET_ENTITY_VELOCITY","h,v3->",a.veh,
        v[1]+ax*scale,v[2]+ay*scale,towards(v[3],goalZ,18*dt)) then
        stopSummon("movement unavailable",false);return
    end
    q.moved=true

end


local function tick(dt)
    hyperHUD=nil
    local paintDirection,topPlus,bracketTap=samplePaintKeys(vise.input)
    local key=vise.input.is_key_down
    local allowCommand=not (key(0x11) or key(0x10) or key(0x12))
    local summonKey=(allowCommand and key(bindings.key[5])==true) or bindings.padDown(vise.input,5,false)
    local summonTap=summonKey and not summonHeld
    summonHeld=summonKey
    local hyperTap=hyperPressed(hyperKey,(not (key(0x11) or key(0x12)) and key(bindings.key[7])==true)
        or bindings.padDown(vise.input,7,false))
    if not vise.native.available() then wheelHUD=nil; return end
    if beltPending then releaseBelt() end
    dt = type(dt) == "number" and math.clamp(dt,0,0.25) or 0
    for i = #late,1,-1 do
        local l=late[i]
        l.t -= dt
        local h
        if l.kind=="bike" then h=near(l.x,l.y,l.z,1.4,BIKE)
        elseif l.kind=="fan" then h=findFan(l.x,l.y,l.z)
        else h=findBody(l.x,l.y,l.z) end
        if h and not managedPart(h) then
            if l.kind=="bike" then discardStagedBike(h)
            elseif l.kind=="fan" then dropFan(h) else drop(h) end
            table.remove(late,i)
        elseif l.t<=0 then table.remove(late,i) end
    end
    local ctrl=vise.input.is_key_down(0x11) and vise.input.is_key_down(0x10)
    local pageUp=vise.input.is_key_down(bindings.key[1])==true
    local apply=pageUp and not (vise.input.is_key_down(0x11) or vise.input.is_key_down(0x10) or vise.input.is_key_down(0x12))
    local back=ctrl and vise.input.is_key_down(0x4a)
    local padBegin=padSpawnRequest(vise.input,spawnPad)
    if padBegin and not job then
        local ped=call("PLAYER::PLAYER_PED_ID","->h")
        padBegin=exists(ped) and not exists(call("PED::GET_VEHICLE_PED_IS_USING","h,b->h",ped,false))
    else
        padBegin=false
    end
    local begin=(apply and not armed) or padBegin
    local undo=back and not restoreArmed
    armed=pageUp
    restoreArmed=back
    local ped=#parked>0 and call("PLAYER::PLAYER_PED_ID","->h") or nil
    local ridden=ped and byVehicle[call("PED::GET_VEHICLE_PED_IS_USING","h,b->h",ped,false)] or nil
    if summonTap and not undo and not begin then
        if summon then
            local q=summon
            local sx,sy=coord(q.bike.veh,0)
            if q.moved and sx and q.phase~="settle" then
                q.landX,q.landY=sx,sy
                summonPhase(q,"settle")
            else
                stopSummon("cancelled",true)
            end
        else
            startSummon(ped)
        end
    end
    if summon and (undo or begin) then stopSummon("cancelled",true) end
    focusBike(ridden or (summon and summon.bike) or parked[#parked])
    if not active or begin then wheelHUD=nil end
    if undo then
        wheelHUD=nil
        if job then fail("cancelled") end
        restore(active)
        return
    end
    local activeReady=active and bikeReady(active)
    if active and not activeReady then
        active.unreadySince=active.unreadySince or paintClock
        if (not summon or summon.bike~=active) and paintClock-active.unreadySince>15 then restore(active) end
    elseif active then
        active.unreadySince=nil
    end
    -- Keep parked bikes passive. Check one at a time to avoid scaling native work
    -- per frame with the number of Oppressors in the world.
    paintClock=paintClock+dt
    serviceClock=serviceClock+dt
    if #parked>1 and serviceClock>=.07 then
        serviceClock=0
        serviceIndex=serviceIndex % #parked + 1
        local a=parked[serviceIndex]
        if a~=active then
            if bikeReady(a) then
                a.unreadySince=nil
                updateRainbow(a)
            else
                a.unreadySince=a.unreadySince or paintClock
                if paintClock-a.unreadySince>15 then restore(a) end
            end
        end
    end
    local shift=vise.input.is_key_down(bindings.key[6]) and not (vise.input.is_key_down(0x11) or vise.input.is_key_down(0x12))
    local commandChord=apply or back
    local boostRequested=shift and not commandChord and not (bindings.key[6]==0x10 and topPlus and ridden~=nil)
    if activeReady and not begin then
        if ridden==active then cyclePaint(active,ped,paintDirection,bracketTap) end
        updateRainbow(active)
        updateFlight(active,dt,boostRequested,commandChord,hyperTap)
        hyperHUD=sampleHyperHUD(active)
        updateExhaust(active,dt)
        updateFan(active,dt)
        -- updateHeadlight(active,dt) -- temporarily off for SixM freeze isolation
        updateJetAudio(active,dt)
        local radial=updateOppressorWheel(active,dt)
        updateRockets(active,dt,radial,commandChord)
    end
    updateSummon(dt,ped)
    if begin and not job then

        start()
    end
    local j=job
    if not j then return end
    j.t += dt
    if j.t>10 then fail("timeout while " .. j.stage);return end
    if j.stage=="load" then
        if call("STREAMING::HAS_MODEL_LOADED","u64->b",BODY) ~= true
          or call("STREAMING::HAS_MODEL_LOADED","u64->b",BIKE) ~= true then return end
        local taken=call("VISE::_CREATE_OBJECT","u64,v3,b->i32",BODY,j.x,j.y,j.z+.15,false)
        if taken==1 then j.stage="prop";j.t=0
        elseif taken~=0 then fail("could not queue body") end
    elseif j.stage=="prop" then
        local obj=findBody(j.x,j.y,j.z+.15)
        if not obj or managedPart(obj) then return end
        j.obj=obj
        call("ENTITY::SET_ENTITY_COLLISION","h,b,b,b->",obj,false,false,false)
        if near(j.x,j.y,j.z,2.6,0) or near(j.x,j.y,j.z,2.6,BIKE) then
            fail("spawn spot became occupied");return
        end
        j.stage="queue";j.t=0
    elseif j.stage=="queue" then
        local taken=call("VISE::_CREATE_VEHICLE","u64,v3,f32->i32",BIKE,j.x,j.y,j.stageZ,j.h)
        if taken==1 then j.stage="bike";j.t=0
        elseif taken~=0 then fail("could not queue bike") end
    elseif j.stage=="bike" then
        local veh=near(j.x,j.y,j.stageZ,1.8,BIKE)
        if not veh or managedPart(veh) then return end
        j.veh=veh
        if not modelIs(j.obj,BODY) then fail("body not available");return end
        if not pcall(vise.native.call,"ENTITY::SET_ENTITY_ALPHA","h,i32,b->",veh,0,false) then
            fail("hidden donor rejected");return
        end
        j.stage="hidden";j.t=0
    elseif j.stage=="hidden" then
        if not modelIs(j.veh,BIKE) or not modelIs(j.obj,BODY) then fail("one part went missing in staging");return end
        local alpha=call("ENTITY::GET_ENTITY_ALPHA","h->i32",j.veh)
        if alpha~=0 then
            if j.t>1.0 then fail("could not confirm donor was hidden") end
            return
        end
        -- Recheck the target spot before moving the invisible donor into view.
        if near(j.x,j.y,j.z,2.6,0) or near(j.x,j.y,j.z,2.6,BIKE) then
            fail("spawn spot became occupied");return
        end
        local moved=pcall(vise.native.call,"ENTITY::SET_ENTITY_COORDS_NO_OFFSET","h,v3,b,b,b,f32->",
            j.veh,j.x,j.y,j.z,false,false,false,0.0)
        if not moved then fail("could not move hidden donor");return end
        local attached=pcall(vise.native.call,"ENTITY::ATTACH_ENTITY_TO_ENTITY","h,h,i32,v3,v3,b,b,b,b,i32->",
            j.obj,j.veh,-1,0,0,0,0,0,0,false,false,false,false,2)
        if not attached then fail("could not attach replacement body");return end
        j.stage="attached";j.t=0
    elseif j.stage=="attached" then
        if not modelIs(j.veh,BIKE) or not modelIs(j.obj,BODY) then
            fail("one part went missing");return
        end
        if call("ENTITY::IS_ENTITY_ATTACHED_TO_ENTITY","h,h->b",j.obj,j.veh) ~= true
          or call("ENTITY::IS_ENTITY_VISIBLE","h->b",j.obj) ~= true then
            j.checks=0
            return
        end
        local ax,ay,az=coord(j.obj,0)
        local bx,by,bz=coord(j.veh,0)
        if not ax or not bx or ((ax-bx)^2+(ay-by)^2+(az-bz)^2)>.35^2 then
            j.checks=0
            return
        end
        if (bx-j.x)^2+(by-j.y)^2>1.10^2 or math.abs(bz-j.z)>1.60 then
            j.checks=0;return
        end
        j.checks += 1
        if j.checks<3 then return end
        -- Keep a failed spawn hidden rather than flashing stock at the player.
        if call("ENTITY::GET_ENTITY_ALPHA","h->i32",j.veh)~=0 then fail("donor lost hidden state");return end
        local a={veh=j.veh,obj=j.obj,confirmed=true}
        paintBody(a)
        parked[#parked+1]=a
        byVehicle[j.veh]=a
        focusBike(a)
        setEngine(j.veh,true)
        job=nil
        release()
        vise.log("Oppressor: body attached; hover follows the bike ignition.")
    end
end
vise.on_tick(tick)
vise.on_unload(function(reason)
    if summon and reason~="shutdown" then stopSummon("unloaded",true) end
    if active then releaseStockHeadlight(active);stopJetAudio(active) end
    if reason ~= "shutdown" then
        if job then fail("unloaded") end
        for i=#parked,1,-1 do restore(parked[i]) end
    end
end)
