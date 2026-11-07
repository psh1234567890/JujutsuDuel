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
        Require(!duel::Valid({1, 0, 0, 0, 16}, true), "Unknown combat flag rejected");
        Require(!duel::Valid({1, 0, 0, 0, duel::StepFlag}, true), "Gojo cannot request Sukuna step");
        Require(!duel::Valid({1, 0, 0, 0, duel::AscendFlag}, false), "Sukuna cannot request Gojo flight");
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
        std::cout << "PASS movement, air, bounds, input validation, punch range/arc/cooldown, truncated header\n";
        return 0;
    }
    catch (const std::exception &e)
    {
        std::cerr << e.what() << '\n';
        return 1;
    }
}
