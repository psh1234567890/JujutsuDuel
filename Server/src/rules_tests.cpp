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
            duel::Move(actor, input);
        }
        Require(std::abs(std::sqrt(actor.x * actor.x + actor.z * actor.z) - duel::Speed) < .001f, "Diagonal speed");
        auto x = actor.x;
        input = {61, 0, 0, -90};
        duel::Move(actor, input);
        Require(actor.x == x, "Release stops movement");
        Require(std::abs(duel::Wrap(actor.yaw)) <= 180, "Wrapped yaw");
        actor.x = duel::Limit;
        input = {62, 1, 0, 0};
        duel::Move(actor, input);
        Require(actor.x == duel::Limit, "Positive boundary");
        actor.x = -duel::Limit;
        input.x = -1;
        duel::Move(actor, input);
        Require(actor.x == -duel::Limit, "Negative boundary");
        Require(!duel::Valid({1, std::numeric_limits<float>::quiet_NaN(), 0, 0}), "NaN rejected");
        Require(!duel::Valid({1, 2, 0, 0}), "Overspeed input rejected");
        Require(!duel::Valid({0, 0, 0, 0}), "Zero sequence rejected");
        Require(!duel::Valid({1, 0, 0, 0, 2}), "Unknown combat flag rejected");
        duel::Actor attacker, target;
        attacker.yaw = 90;
        target.x = 2;
        Require(duel::PunchInRange(attacker, target), "Forward punch reaches target");
        target.x = 2.2f;
        Require(!duel::PunchInRange(attacker, target), "Outside punch range");
        target.x = -1;
        Require(!duel::PunchInRange(attacker, target), "Rear target rejected");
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
        std::cout << "PASS movement, bounds, input validation, punch range/arc/cooldown, truncated header\n";
        return 0;
    }
    catch (const std::exception &e)
    {
        std::cerr << e.what() << '\n';
        return 1;
    }
}
