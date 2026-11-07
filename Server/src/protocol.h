#pragma once
#include "rules.generated.h"
#include <algorithm>
#include <cmath>
#include <cstdint>
#include <cstring>
#include <stdexcept>
#include <vector>

namespace duel
{
constexpr uint32_t Magic = 0x314e444a; // JDN1, little endian, Windows x64 wire format.
constexpr uint16_t Version = 6;
constexpr float Limit = ArenaHalf - Radius;
constexpr float Step = 1.f / TickRate;
constexpr int MaxBatch = 8, MaxQueue = 32, MaxMessagesPerSecond = 180;
constexpr int MaxHealth = 100, PunchDamage = 20;
constexpr uint32_t PunchWindupTicks = 7, PunchCooldownTicks = 27;
constexpr float PunchRange = 2.1f, PunchArcCosine = .5f;
constexpr uint8_t PunchFlag = 1, AscendFlag = 2, StepFlag = 4, DescendFlag = 8;
constexpr uint8_t DefenseFlag = 16, InfinityActive = 1, AmplificationActive = 2;
constexpr uint8_t CleaveFlag = 32, AoFlag = 64;
constexpr int MaxEnergy = 1000, InfinityCost = 10, AmplificationCost = 2;
constexpr uint32_t InfinityCooldownTicks = 300, AmplificationDrainTicks = 12;
constexpr float AmplificationContactRange = 1.8f;
constexpr int CleaveCost = 25, CleaveDamage = 55;
// Online Ao: immediate server-owned forward burst after windup, not the local persistent pull field.
constexpr int AoCost = 35, AoDamage = 30;
constexpr uint32_t AoWindupTicks = 12, AoBusyTicks = 35, AoCooldownTicks = 90;
constexpr float AoRange = 5.f, AoArcCosine = .7f, AoVerticalRange = 2.f;
constexpr uint32_t CleaveWindupTicks = 11, CleaveBusyTicks = 38, CleaveCooldownTicks = 60;
constexpr float CleaveCenterDistance = 1.2f, CleaveCenterHeight = 1.1f;
constexpr float CleaveSphereRadius = .6f, CleaveMaximumReach = 1.8f;
constexpr float ActorCapsuleRadius = .45f, ActorCapsuleHeight = 2.f;
constexpr uint8_t Waiting = 0, Fighting = 1, Finished = 2;

enum Type : uint8_t
{
    Hello = 1,
    Welcome = 2,
    Inputs = 3,
    Snapshot = 4,
    Ping = 5,
    Pong = 6,
    RoundState = 7,
    RestartReady = 8
};

struct Input
{
    uint32_t sequence;
    float x, z, yaw;
    uint8_t flags = 0;
};

struct Actor
{
    float x = 0, y = 0, z = 0, yaw = 0, vx = 0, vy = 0, vz = 0;
    float stepHeight = 0;
    uint8_t stepTicks = 0;
    uint32_t lastInput = 0, punchSerial = 0, impactTick = 0, nextPunchTick = 0;
    uint32_t cleaveSerial = 0, cleaveHitSerial = 0, cleaveImpactTick = 0, cleaveBusyUntilTick = 0, nextCleaveTick = 0;
    uint32_t aoSerial = 0, aoHitSerial = 0, aoImpactTick = 0, aoBusyUntilTick = 0, nextAoTick = 0;
    int health = MaxHealth;
    int energy = MaxEnergy;
    uint8_t defense = 0;
    uint32_t nextDefenseTick = 0;
};

inline float Wrap(float angle)
{
    return angle - 360.f * std::floor((angle + 180.f) / 360.f);
}

inline bool Valid(const Input &i, bool gojo)
{
    return i.sequence > 0 && std::isfinite(i.x) && std::isfinite(i.z) && std::isfinite(i.yaw) && std::abs(i.x) <= 1.f &&
           std::abs(i.z) <= 1.f && std::abs(i.yaw) <= 180.f &&
           (i.flags & ~uint8_t(PunchFlag | AscendFlag | StepFlag | DescendFlag | DefenseFlag | CleaveFlag | AoFlag)) == 0 &&
           (gojo ? (i.flags & (StepFlag | CleaveFlag)) == 0 : (i.flags & (AscendFlag | AoFlag)) == 0);
}

inline void TickDefense(Actor &a, uint8_t flags, bool gojo, uint32_t tick)
{
    const uint8_t active = gojo ? InfinityActive : AmplificationActive;
    if (a.health <= 0)
    {
        a.defense = 0;
        return;
    }
    if (flags & DefenseFlag)
    {
        if (a.defense & active)
        {
            a.defense = 0;
        }
        else if (gojo ? tick >= a.nextDefenseTick && a.energy >= InfinityCost
                      : tick >= a.cleaveBusyUntilTick && a.energy >= AmplificationCost)
        {
            a.defense = active;
            a.energy -= gojo ? InfinityCost : AmplificationCost;
            a.nextDefenseTick = tick + (gojo ? InfinityCooldownTicks : AmplificationDrainTicks);
        }
    }
    if (!gojo && (a.defense & AmplificationActive) && tick >= a.nextDefenseTick)
    {
        if (a.energy >= AmplificationCost)
        {
            a.energy -= AmplificationCost;
            a.nextDefenseTick = tick + AmplificationDrainTicks;
        }
        else
        {
            a.defense = 0;
        }
    }
}

inline bool BlocksPunch(const Actor &attacker, const Actor &target)
{
    if ((target.defense & InfinityActive) == 0)
    {
        return false;
    }
    if ((attacker.defense & AmplificationActive) == 0)
    {
        return true;
    }
    const float dx = target.x - attacker.x, dy = target.y - attacker.y, dz = target.z - attacker.z;
    return dx * dx + dy * dy + dz * dz > AmplificationContactRange * AmplificationContactRange;
}

inline bool StartPunch(Actor &a, uint32_t tick)
{
    if (a.health <= 0 || tick < a.nextPunchTick || tick < a.cleaveBusyUntilTick || tick < a.aoBusyUntilTick)
    {
        return false;
    }
    a.impactTick = tick + PunchWindupTicks;
    a.nextPunchTick = tick + PunchCooldownTicks;
    ++a.punchSerial;
    return true;
}

inline bool StartCleave(Actor &a, uint32_t tick)
{
    if (a.health <= 0 || a.energy < CleaveCost || (a.defense & AmplificationActive) != 0 || tick < a.nextCleaveTick ||
        tick < a.cleaveBusyUntilTick || tick < a.nextPunchTick)
    {
        return false;
    }
    a.energy -= CleaveCost;
    a.cleaveImpactTick = tick + CleaveWindupTicks;
    a.cleaveBusyUntilTick = tick + CleaveBusyTicks;
    a.nextCleaveTick = tick + CleaveCooldownTicks;
    ++a.cleaveSerial;
    return true;
}

inline bool StartAo(Actor &a, uint32_t tick)
{
    if (a.health <= 0 || a.energy < AoCost || tick < a.nextAoTick || tick < a.aoBusyUntilTick ||
        tick < a.nextPunchTick)
    {
        return false;
    }
    a.energy -= AoCost;
    a.aoImpactTick = tick + AoWindupTicks;
    a.aoBusyUntilTick = tick + AoBusyTicks;
    a.nextAoTick = tick + AoCooldownTicks;
    ++a.aoSerial;
    return true;
}

inline bool AoInRange(const Actor &attacker, const Actor &target)
{
    if (attacker.health <= 0 || target.health <= 0)
    {
        return false;
    }
    const float dx = target.x - attacker.x, dz = target.z - attacker.z;
    const float horizontalSquared = dx * dx + dz * dz;
    if (horizontalSquared < .0001f || horizontalSquared > AoRange * AoRange ||
        std::abs(target.y - attacker.y) > AoVerticalRange)
    {
        return false;
    }
    const float radians = attacker.yaw * .017453292519943295f;
    return (std::sin(radians) * dx + std::cos(radians) * dz) / std::sqrt(horizontalSquared) >= AoArcCosine;
}

inline bool CleaveInRange(const Actor &attacker, const Actor &target)
{
    if (attacker.health <= 0 || target.health <= 0)
    {
        return false;
    }
    const float radians = attacker.yaw * .017453292519943295f;
    const float forwardX = std::sin(radians), forwardZ = std::cos(radians);
    const float centerX = attacker.x + forwardX * CleaveCenterDistance;
    const float centerY = attacker.y + CleaveCenterHeight;
    const float centerZ = attacker.z + forwardZ * CleaveCenterDistance;
    const float horizontalX = centerX - target.x, horizontalZ = centerZ - target.z;
    const float horizontalDistance = std::sqrt(horizontalX * horizontalX + horizontalZ * horizontalZ);
    const float bodyY =
        std::clamp(centerY, target.y + ActorCapsuleRadius, target.y + ActorCapsuleHeight - ActorCapsuleRadius);
    const float contactScale = horizontalDistance > ActorCapsuleRadius ? ActorCapsuleRadius / horizontalDistance : 1.f;
    const float contactX = target.x + horizontalX * contactScale;
    const float contactZ = target.z + horizontalZ * contactScale;
    const float sphereX = centerX - contactX, sphereY = centerY - bodyY, sphereZ = centerZ - contactZ;
    if (sphereX * sphereX + sphereY * sphereY + sphereZ * sphereZ > CleaveSphereRadius * CleaveSphereRadius)
    {
        return false;
    }
    const float reachX = contactX - attacker.x, reachY = bodyY - centerY, reachZ = contactZ - attacker.z;
    const float reachSquared = reachX * reachX + reachY * reachY + reachZ * reachZ;
    const float forwardDistance = std::sqrt(reachX * reachX + reachZ * reachZ);
    return reachSquared <= CleaveMaximumReach * CleaveMaximumReach && forwardDistance > .001f &&
           (forwardX * reachX + forwardZ * reachZ) / forwardDistance >= PunchArcCosine;
}

inline bool PunchInRange(const Actor &attacker, const Actor &target)
{
    if (attacker.health <= 0 || target.health <= 0)
    {
        return false;
    }
    const float dx = target.x - attacker.x, dy = target.y - attacker.y, dz = target.z - attacker.z;
    const float horizontalSquared = dx * dx + dz * dz;
    if (horizontalSquared + dy * dy > PunchRange * PunchRange || horizontalSquared < .0001f)
    {
        return false;
    }
    const float radians = attacker.yaw * .017453292519943295f;
    return (std::sin(radians) * dx + std::cos(radians) * dz) / std::sqrt(horizontalSquared) >= PunchArcCosine;
}

inline void Move(Actor &a, const Input &i, bool gojo)
{
    float magnitude = std::sqrt(i.x * i.x + i.z * i.z), scale = std::max(1.f, magnitude);
    float oldX = a.x, oldZ = a.z;
    a.x = std::clamp(a.x + i.x / scale * Speed * Step, -Limit, Limit);
    a.z = std::clamp(a.z + i.z / scale * Speed * Step, -Limit, Limit);
    a.vx = (a.x - oldX) / Step;
    a.vz = (a.z - oldZ) / Step;
    a.yaw = Wrap(a.yaw + std::clamp(Wrap(i.yaw - a.yaw), -TurnSpeed * Step, TurnSpeed * Step));
    const float oldY = a.y;
    if (i.flags & DescendFlag)
    {
        a.stepTicks = 0;
        a.vy = -VerticalSpeed;
        a.y = std::max(0.f, a.y - VerticalSpeed * Step);
    }
    else if (gojo)
    {
        a.y = (i.flags & AscendFlag) ? std::min(AirCeiling, a.y + VerticalSpeed * Step) : (a.y < .12f ? 0.f : a.y);
    }
    else
    {
        if (i.flags & StepFlag)
        {
            a.stepHeight = std::min(AirCeiling, a.y + AirStepHeight);
            a.stepTicks = AirStepTicks;
            a.vy = 0;
        }
        if (a.stepTicks > 0)
        {
            a.y = std::min(a.stepHeight, a.y + VerticalSpeed * Step);
            a.vy = (a.y - oldY) / Step;
            --a.stepTicks;
        }
        else if (a.y > 0)
        {
            a.vy += Gravity * Step;
            a.y = std::max(0.f, a.y + a.vy * Step);
        }
    }
    if (a.y == 0)
    {
        a.vy = 0;
    }
    else if (gojo || (i.flags & DescendFlag))
    {
        a.vy = (a.y - oldY) / Step;
    }
    if (i.sequence > 0)
    {
        a.lastInput = i.sequence;
    }
}

struct Writer
{
    std::vector<uint8_t> bytes;

    template <class T> void put(T value)
    {
        auto p = reinterpret_cast<const uint8_t *>(&value);
        bytes.insert(bytes.end(), p, p + sizeof(T));
    }

    explicit Writer(Type type)
    {
        put(Magic);
        put(Version);
        put(static_cast<uint8_t>(type));
        put(uint8_t(0));
    }
};

struct Reader
{
    const uint8_t *bytes;
    size_t length, offset = 0;

    template <class T> T get()
    {
        if (offset + sizeof(T) > length)
        {
            throw std::runtime_error("Truncated message");
        }
        T v;
        memcpy(&v, bytes + offset, sizeof(T));
        offset += sizeof(T);
        return v;
    }

    Type header()
    {
        if (get<uint32_t>() != Magic || get<uint16_t>() != Version)
        {
            throw std::runtime_error("Protocol mismatch");
        }
        auto type = static_cast<Type>(get<uint8_t>());
        if (get<uint8_t>() != 0)
        {
            throw std::runtime_error("Reserved flags");
        }
        return type;
    }

    void end()
    {
        if (offset != length)
        {
            throw std::runtime_error("Message length");
        }
    }
};
} // namespace duel
