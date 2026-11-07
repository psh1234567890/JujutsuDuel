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
        blueTarget.x = 4.8f;
        Require(duel::AoInRange(blue, blueTarget), "Ao reaches within forward range");
        blueTarget.x = 5.1f;
        Require(!duel::AoInRange(blue, blueTarget), "Ao rejects distant target");
        blueTarget.x = -3.f;
        Require(!duel::AoInRange(blue, blueTarget), "Ao rejects rear target");
        blueTarget.x = 3.f;
        blueTarget.y = 2.1f;
        Require(!duel::AoInRange(blue, blueTarget), "Ao rejects vertical miss");
        blueTarget.y = 0;
        Require(duel::StartAo(blue, 100), "Ao cast starts");
        Require(blue.energy == 965 && blue.aoSerial == 1 && blue.aoImpactTick == 112,
                "Ao charges once and schedules windup");
        Require(!duel::StartPunch(blue, 101), "Ao busy blocks punch");
        Require(!duel::StartAo(blue, 189) && blue.energy == 965, "Ao cooldown rejects repeat");
        Require(duel::StartAo(blue, 190), "Ao cooldown permits repeat");
        blue.energy = 34;
        Require(!duel::StartAo(blue, 280), "Ao rejects insufficient energy");
        blue.health = 0;
        blue.energy = 100;
        Require(!duel::StartAo(blue, 280), "Ao rejects defeated caster");
        duel::Actor cleaver, victim;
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
