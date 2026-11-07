#include "protocol.h"
#include <iostream>
#include <limits>

void Require(bool condition, const char *message)
{
    if (!condition)
    {
        throw std::runtime_error(message);
    }
}

int main()
{
    try
    {
        duel::Actor actor;
        duel::Input input{1, 1, 1, 180};
        for (uint32_t n = 1; n <= 60; ++n)
        {
            input.sequence = n;
            duel::Move(actor, input, true);
        }
        Require(std::abs(std::sqrt(actor.x * actor.x + actor.z * actor.z) - duel::Speed) < .001f, "Diagonal speed");
        auto x = actor.x;
        input = {61, 0, 0, -90};
        duel::Move(actor, input, true);
        Require(actor.x == x, "Release stops movement");
        Require(std::abs(duel::Wrap(actor.yaw)) <= 180, "Wrapped yaw");
        actor.x = duel::Limit;
        input = {62, 1, 0, 0};
        duel::Move(actor, input, true);
        Require(actor.x == duel::Limit, "Positive boundary");
        actor.x = -duel::Limit;
        input.x = -1;
        duel::Move(actor, input, true);
        Require(actor.x == -duel::Limit, "Negative boundary");
        Require(!duel::Valid({1, std::numeric_limits<float>::quiet_NaN(), 0, 0}, true), "NaN rejected");
        Require(!duel::Valid({1, 2, 0, 0}, true), "Overspeed input rejected");
        Require(!duel::Valid({0, 0, 0, 0}, true), "Zero sequence rejected");
        Require(!duel::Valid({1, 0, 0, 0, 128}, true), "Unknown combat flag rejected");
        Require(!duel::Valid({1, 0, 0, 0, duel::StepFlag}, true), "Gojo cannot request Sukuna step");
        Require(!duel::Valid({1, 0, 0, 0, duel::AscendFlag}, false), "Sukuna cannot request Gojo flight");
        Require(duel::Valid({1, 0, 0, 0, duel::DefenseFlag}, true), "Gojo defense toggle is valid");
        Require(duel::Valid({1, 0, 0, 0, duel::DefenseFlag}, false), "Sukuna defense toggle is valid");
        Require(!duel::Valid({1, 0, 0, 0, duel::CleaveFlag}, true), "Gojo cannot request Cleave");
        Require(duel::Valid({1, 0, 0, 0, duel::CleaveFlag}, false), "Sukuna Cleave request is valid");
        Require(duel::Valid({1, 0, 0, 0, duel::AoFlag}, true), "Gojo Ao request is valid");
        Require(!duel::Valid({1, 0, 0, 0, duel::AoFlag}, false), "Sukuna cannot request Ao");
        Require(duel::Valid({1, 0, 0, 0, 0, -3}, true), "Gojo negative range accepted");
        Require(duel::Valid({1, 0, 0, 0, 0, 3}, true), "Gojo positive range accepted");
        Require(!duel::Valid({1, 0, 0, 0, 0, -4}, true), "Range less than -3 rejected");
        Require(!duel::Valid({1, 0, 0, 0, 0, 4}, true), "Range greater than 3 rejected");
        Require(!duel::Valid({1, 0, 0, 0, 0, 1}, false), "Sukuna range change rejected");
        Require(duel::Valid({1, 0, 0, 0, 0, 0}, false), "Sukuna zero range accepted");
        duel::Actor selected;
        Require(selected.aoSelectedRange == 12.f, "Ao starts at default 12m range");
        duel::AdjustAoRange(selected, 3);
        Require(selected.aoSelectedRange == 12.f, "Scroll ignored before held Ao");
        Require(duel::StartAo(selected, 1), "Create held Ao for range selection");
        Require(selected.aoRemaining == 12.f && selected.energy == 975, "Initial Ao held range/cost");
        duel::AdjustAoRange(selected, -3);
        Require(selected.aoSelectedRange == 6.f && selected.aoRemaining == 6.f, "Held Ao reduces range by 6m");
        duel::AdjustAoRange(selected, -3);
        Require(selected.aoSelectedRange == 4.f && selected.aoRemaining == 4.f, "Ao minimum range clamps to 4m");
        duel::AdjustAoRange(selected, 3);
        duel::AdjustAoRange(selected, 3);
        duel::AdjustAoRange(selected, 3);
        Require(selected.aoSelectedRange == 20.f && selected.aoRemaining == 20.f, "Ao maximum range clamps to 20m");
        const int energyBeforeLaunch = selected.energy;
        Require(duel::StartAo(selected, 3), "Selected range Ao launches");
        Require(selected.aoRemaining == 20.f && selected.energy == energyBeforeLaunch,
                "Selected flight range and no duplicate launch charge");
        duel::AdjustAoRange(selected, -3);
        Require(selected.aoSelectedRange == 20.f && selected.aoRemaining == 20.f,
                "Range adjustment ignored during flight");
        duel::Actor farAway;
        farAway.x = 40.f;
        for (uint32_t frame = 4; frame < 130 && selected.aoPhase == duel::AoFlying; ++frame)
        {
            Require(!duel::TickAo(selected, farAway, frame), "Long range Ao no contact");
        }
        Require(selected.aoPhase == duel::AoField && selected.aoRemaining == 0.f,
                "Selected range Ao becomes field at endpoint");
        Require(std::abs(selected.aoZ - (0.7f + 20.f)) < 0.001f, "20m endpoint reached");
        duel::AdjustAoRange(selected, -3);
        Require(selected.aoSelectedRange == 20.f, "Range adjustment ignored during field");
        duel::TickAo(selected, farAway, selected.aoExpireTick);
        Require(selected.aoPhase == duel::AoEmpty, "Ao cycle expired");
        Require(duel::StartAo(selected, selected.aoExpireTick + 1), "Ao can be recreated with persisted range");
        Require(selected.aoSelectedRange == 20.f && selected.aoRemaining == 20.f && selected.energy == 950,
                "Range persists across Ao cycles and each creation costs 25");
        duel::AdjustAoRange(selected, -3);
        Require(selected.aoSelectedRange == 14.f && selected.aoRemaining == 14.f,
                "Range selection remains editable in next held cycle");
        duel::Actor flying;
        for (uint32_t n = 1; n <= 120; ++n)
        {
            duel::Move(flying, {n, 0, 0, 0, duel::AscendFlag}, true);
        }
        Require(flying.y == duel::AirCeiling, "Gojo flight ceiling");
        duel::Move(flying, {121, 0, 0, 0, 0}, true);
        Require(flying.y == duel::AirCeiling, "Gojo hovers on release");
        for (uint32_t n = 122; n < 250; ++n)
        {
            duel::Move(flying, {n, 0, 0, 0, duel::DescendFlag}, true);
        }
        Require(flying.y == 0 && flying.vy == 0, "Gojo lands");
        duel::Actor stepping;
        duel::Move(stepping, {1, 0, 0, 0, duel::StepFlag}, false);
        for (uint32_t n = 2; n <= duel::AirStepTicks; ++n)
        {
            duel::Move(stepping, {n, 0, 0, 0, 0}, false);
        }
        Require(std::abs(stepping.y - duel::AirStepHeight) < .001f, "Sukuna step height");
        for (uint32_t n = duel::AirStepTicks + 1; n < 240; ++n)
        {
            duel::Move(stepping, {n, 0, 0, 0, 0}, false);
        }
        Require(stepping.y == 0 && stepping.vy == 0, "Sukuna falls after step");
        duel::Actor attacker, target;
        attacker.yaw = 90;
        target.x = 2;
        Require(duel::PunchInRange(attacker, target), "Forward punch reaches target");
        target.x = 2.2f;
        Require(!duel::PunchInRange(attacker, target), "Outside punch range");
        target.x = -1;
        Require(!duel::PunchInRange(attacker, target), "Rear target rejected");
        target.x = 2;
        target.y = 3;
        Require(!duel::PunchInRange(attacker, target), "Vertical punch range enforced");
        duel::Actor gojo, sukuna;
        gojo.x = -1.6f;
        duel::TickDefense(gojo, duel::DefenseFlag, true, 10);
        Require(gojo.defense == duel::InfinityActive && gojo.energy == 990, "Infinity activation costs energy");
        Require(duel::BlocksPunch(sukuna, gojo), "Infinity blocks ordinary punch");
        duel::TickDefense(sukuna, duel::DefenseFlag, false, 11);
        Require(sukuna.defense == duel::AmplificationActive && sukuna.energy == 998,
                "Amplification activation costs energy");
        Require(!duel::BlocksPunch(sukuna, gojo), "Amplification bypasses Infinity at contact distance");
        gojo.x = -1.9f;
        Require(duel::BlocksPunch(sukuna, gojo), "Amplification cannot bypass outside contact range");
        duel::TickDefense(gojo, duel::DefenseFlag, true, 12);
        Require(gojo.defense == 0, "Infinity toggle off");
        duel::TickDefense(gojo, duel::DefenseFlag, true, 13);
        Require(gojo.defense == 0 && gojo.energy == 990, "Infinity cooldown prevents immediate restart");
        duel::TickDefense(gojo, duel::DefenseFlag, true, 310);
        Require(gojo.defense == duel::InfinityActive && gojo.energy == 980, "Infinity reactivation after cooldown");
        duel::TickDefense(sukuna, 0, false, 23);
        Require(sukuna.energy == 996, "Amplification maintenance cost");
        sukuna.energy = 1;
        duel::TickDefense(sukuna, 0, false, 35);
        Require(sukuna.defense == 0, "Amplification ends when energy is exhausted");
        duel::Actor blue, blueTarget;
        blue.yaw = 90.f;
        blueTarget.x = 10.f;
        Require(duel::StartAo(blue, 100), "Q creates held Ao");
        Require(blue.aoPhase == duel::AoHeld && blue.energy == 975 && blue.aoSerial == 1,
                "Held Ao costs 25 once");
        Require(!duel::StartPunch(blue, 101), "Held Ao prevents punch");
        Require(duel::StartAo(blue, 102), "Second Q launches held Ao");
        Require(blue.aoPhase == duel::AoFlying && blue.aoLaunchSerial == 1 && blue.energy == 975,
                "Ao launches without a second charge");
        Require(!duel::StartAo(blue, 103), "Flying Ao cannot be replaced");
        for (uint32_t tick = 103; tick < 125 && blue.aoPhase == duel::AoFlying; ++tick)
        {
            Require(!duel::TickAo(blue, blueTarget, tick), "Out-of-range target not hit");
        }
        Require(blue.aoPhase == duel::AoFlying, "Ao remains in flight until contact or 12m endpoint");
        bool contacted = false;
        for (uint32_t tick = 125; tick < 170 && blue.aoPhase == duel::AoFlying; ++tick)
        {
            contacted |= duel::TickAo(blue, blueTarget, tick);
        }
        Require(contacted && blue.aoPhase == duel::AoField && blue.aoHitSerial == 1,
                "Ao contacts capsule once and becomes field");
        Require(!duel::StartAo(blue, 170), "Ao cannot be recreated during its field");
        blueTarget.x = blue.aoX + 2.f;
        blueTarget.z = blue.aoZ;
        auto beforePull = blueTarget.x;
        duel::PullByAoField(blue, blueTarget);
        Require(blueTarget.x < beforePull, "Ao persistent field pulls target toward orb");
        blueTarget.defense = duel::AmplificationActive;
        auto amplifiedBefore = blueTarget.x;
        duel::PullByAoField(blue, blueTarget);
        Require(blueTarget.x < amplifiedBefore, "Amplification does not cancel Ao attraction");
        duel::TickAo(blue, blueTarget, blue.aoExpireTick);
        Require(blue.aoPhase == duel::AoEmpty, "Ao field expires after three seconds");
        Require(duel::StartAo(blue, blue.aoExpireTick + 1), "Fresh Ao can be created after expiration");
        blue.energy = 0;
        blue.aoPhase = duel::AoEmpty;
        Require(!duel::StartAo(blue, blue.aoExpireTick + 2), "Ao requires creation energy");
        blue.health = 0;
        blue.energy = 100;
        Require(!duel::StartAo(blue, blue.aoExpireTick + 3), "Defeated caster cannot create Ao");
        duel::Actor amplifiedCaster, amplifiedTarget;
        amplifiedCaster.yaw = 90.f;
        amplifiedTarget.x = 2.f;
        amplifiedTarget.defense = duel::AmplificationActive;
        Require(duel::StartAo(amplifiedCaster, 1) && duel::StartAo(amplifiedCaster, 3),
                "Amplification scenario launches Ao");
        bool amplifiedHit = false;
        for (uint32_t frame = 4; frame < 30; ++frame)
        {
            amplifiedHit |= duel::TickAo(amplifiedCaster, amplifiedTarget, frame);
        }
        Require(amplifiedHit && amplifiedCaster.aoHitSerial == 1,
                "Domain amplification does not grant immunity from Ao contact");
        Require(!duel::TickAo(amplifiedCaster, amplifiedTarget, 30),
                "Persistent Ao cannot repeat contact damage");        duel::Actor missed, distant;
        missed.yaw = 90.f;
        distant.x = 30.f;
        Require(duel::StartAo(missed, 1) && duel::StartAo(missed, 3),
                "Ao can be held and launched without requiring a cast cooldown");
        bool missedContact = false;
        for (uint32_t frame = 4; frame < 100 && missed.aoPhase == duel::AoFlying; ++frame)
        {
            missedContact |= duel::TickAo(missed, distant, frame);
        }
        Require(!missedContact && missed.aoPhase == duel::AoField &&
                missed.aoHitSerial == 0 && missed.aoRemaining == 0.f,
                "Ao endpoint creates field even without a target hit");
        const float endX = missed.aoX;
        Require(std::abs(endX - (std::sin(90.f * .017453292519943295f) * (.7f + duel::AoDistance))) < .001f,
                "Ao travels selected 12m from held origin");
        duel::Actor nearTarget;
        nearTarget.x = missed.aoX + 2.9f;
        nearTarget.z = missed.aoZ;
        auto pullStart = nearTarget.x;
        duel::PullByAoField(missed, nearTarget);
        Require(nearTarget.x < pullStart && nearTarget.x >= pullStart - duel::AoPullSpeed * duel::Step - .0001f,
                "Field pull respects radius and maximum 3m/s");
        nearTarget.x = missed.aoX + 3.1f;
        pullStart = nearTarget.x;
        duel::PullByAoField(missed, nearTarget);
        Require(nearTarget.x == pullStart, "Field does not pull outside 3m radius");
        duel::TickAo(missed, distant, missed.aoExpireTick);
        Require(missed.aoPhase == duel::AoEmpty, "Unhit field expires exactly on its lifetime tick");        duel::Actor cleaver, victim;
        cleaver.yaw = 90;
        victim.x = 2.f;
        Require(duel::CleaveInRange(cleaver, victim), "Cleave reaches front capsule");
        victim.x = 2.3f;
        Require(!duel::CleaveInRange(cleaver, victim), "Cleave rejects outside reach");
        victim.x = -2.f;
        Require(!duel::CleaveInRange(cleaver, victim), "Cleave rejects rear target");
        victim.x = 2.f;
        victim.y = 3.f;
        Require(!duel::CleaveInRange(cleaver, victim), "Cleave rejects vertical miss");
        Require(duel::StartCleave(cleaver, 100), "Cleave starts");
        Require(cleaver.energy == 975 && cleaver.cleaveSerial == 1 && cleaver.cleaveImpactTick == 111,
                "Cleave paid once and scheduled impact");
        Require(!duel::StartPunch(cleaver, 101), "Cleave prevents overlapping punch");
        duel::TickDefense(cleaver, duel::DefenseFlag, false, 101);
        Require(cleaver.defense == 0, "Amplification cannot start during Cleave");
        Require(!duel::StartCleave(cleaver, 159) && cleaver.energy == 975, "Cleave cooldown rejects repeat");
        Require(duel::StartCleave(cleaver, 160), "Cleave cooldown permits repeat");
        cleaver.defense = duel::AmplificationActive;
        Require(!duel::StartCleave(cleaver, 220), "Amplification prevents Cleave");
        cleaver.defense = 0;
        cleaver.energy = 24;
        Require(!duel::StartCleave(cleaver, 220), "Insufficient energy prevents Cleave");
        Require(duel::StartPunch(attacker, 10), "First punch starts");
        Require(attacker.impactTick == 17 && attacker.punchSerial == 1, "Windup and visual event");
        Require(!duel::StartPunch(attacker, 36), "Cooldown rejects early repeat");
        Require(duel::StartPunch(attacker, 37), "Cooldown allows next punch");
        attacker.health = 0;
        Require(!duel::StartPunch(attacker, 100), "Defeated actor cannot punch");
        bool rejected = false;
        uint8_t b[2] = {};
        try
        {
            duel::Reader{b, 2}.header();
        }
        catch (...)
        {
            rejected = true;
        }
        Require(rejected, "Truncated header rejected");
        std::cout << "PASS movement, air, defense, Cleave, bounds, input validation, punch range/arc/cooldown, "
                     "truncated header\n";
        return 0;
    }
    catch (const std::exception &e)
    {
        std::cerr << e.what() << '\n';
        return 1;
    }
}
