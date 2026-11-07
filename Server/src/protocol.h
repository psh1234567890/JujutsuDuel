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
constexpr uint16_t Version = 8;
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
// AoOrb.prefab / HeldSpell.cs: paid creation, held orb, 15m/s flight, 3s attraction field.
constexpr int AoCost = 25, AoDamage = 40;
constexpr float AoSpeed = 15.f, AoDistance = 12.f, AoOrbRadius = .24f;
constexpr float AoPullRadius = 3.f, AoPullSpeed = 3.f;
constexpr uint32_t AoPersistentTicks = 3 * TickRate;
constexpr uint8_t AoEmpty = 0, AoHeld = 1, AoFlying = 2, AoField = 3;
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
    int8_t rangeSteps = 0;
};

struct Actor
{
    float x = 0, y = 0, z = 0, yaw = 0, vx = 0, vy = 0, vz = 0;
    float stepHeight = 0;
    uint8_t stepTicks = 0;
    uint32_t lastInput = 0, punchSerial = 0, impactTick = 0, nextPunchTick = 0;
    uint32_t cleaveSerial = 0, cleaveHitSerial = 0, cleaveImpactTick = 0, cleaveBusyUntilTick = 0, nextCleaveTick = 0;
    uint32_t aoSerial = 0, aoHitSerial = 0, aoLaunchSerial = 0, aoExpireTick = 0;
    uint8_t aoPhase = AoEmpty;
    float aoX = 0, aoY = 0, aoZ = 0, aoDx = 0, aoDz = 0, aoRemaining = 0;
    float aoSelectedRange = AoDistance;
    bool aoPressed = false;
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
           i.rangeSteps >= -3 && i.rangeSteps <= 3 &&
           (gojo ? (i.flags & (StepFlag | CleaveFlag)) == 0
                 : (i.flags & (AscendFlag | AoFlag)) == 0 && i.rangeSteps == 0);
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
    if (a.health <= 0 || tick < a.nextPunchTick || tick < a.cleaveBusyUntilTick || a.aoPhase == AoHeld)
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

inline void PositionHeldAo(Actor &a)
{
    const float radians = a.yaw * .017453292519943295f;
    a.aoX = a.x + std::sin(radians) * .7f;
    a.aoY = a.y + 1.2f;
    a.aoZ = a.z + std::cos(radians) * .7f;
}

inline void AdjustAoRange(Actor &a, int8_t rangeSteps)
{
    if (a.aoPhase != AoHeld || a.health <= 0)
    {
        return;
    }
    a.aoSelectedRange = std::clamp(a.aoSelectedRange + static_cast<float>(rangeSteps) * 2.f, 4.f, 20.f);
    a.aoRemaining = a.aoSelectedRange;
}

// Call only on a fresh Q press. Local HeldSpell.TryToggle has no cast cooldown.
inline bool StartAo(Actor &a, uint32_t tick)
{
    if (a.health <= 0 || tick < a.nextPunchTick || tick < a.cleaveBusyUntilTick)
    {
        return false;
    }
    if (a.aoPhase == AoHeld)
    {
        const float radians = a.yaw * .017453292519943295f;
        a.aoDx = std::sin(radians);
        a.aoDz = std::cos(radians);
        a.aoRemaining = a.aoSelectedRange;
        a.aoPhase = AoFlying;
        ++a.aoLaunchSerial;
        return true;
    }
    if (a.aoPhase != AoEmpty || a.energy < AoCost)
    {
        return false;
    }
    a.energy -= AoCost;
    a.aoPhase = AoHeld;
    a.aoRemaining = a.aoSelectedRange;
    PositionHeldAo(a);
    ++a.aoSerial;
    return true;
}

// Deterministic server simulation of the horizontal projectile and target capsule.
// No arena wall geometry is currently represented in native rules.
inline bool TickAo(Actor &caster, const Actor &target, uint32_t tick)
{
    if (caster.health <= 0)
    {
        caster.aoPhase = AoEmpty;
        return false;
    }
    if (caster.aoPhase == AoHeld)
    {
        PositionHeldAo(caster);
        return false;
    }
    if (caster.aoPhase == AoField)
    {
        if (tick >= caster.aoExpireTick)
        {
            caster.aoPhase = AoEmpty;
        }
        return false;
    }
    if (caster.aoPhase != AoFlying)
    {
        return false;
    }
    const float distance = std::min(AoSpeed * Step, caster.aoRemaining);
    const float fromX = caster.aoX, fromZ = caster.aoZ;
    caster.aoX += caster.aoDx * distance;
    caster.aoZ += caster.aoDz * distance;
    caster.aoRemaining -= distance;

    // Swept horizontal segment versus a capsule, with the projectile sphere radius included.
    const float offsetX = target.x - fromX, offsetZ = target.z - fromZ;
    const float along = std::clamp(offsetX * caster.aoDx + offsetZ * caster.aoDz, 0.f, distance);
    const float closestX = fromX + caster.aoDx * along, closestZ = fromZ + caster.aoDz * along;
    const float dx = target.x - closestX, dz = target.z - closestZ;
    const float bodyY = std::clamp(caster.aoY, target.y + ActorCapsuleRadius,
                                  target.y + ActorCapsuleHeight - ActorCapsuleRadius);
    const float dy = caster.aoY - bodyY;
    const bool contact = target.health > 0 &&
        dx * dx + dz * dz + dy * dy <=
            (ActorCapsuleRadius + AoOrbRadius) * (ActorCapsuleRadius + AoOrbRadius);
    if (contact)
    {
        caster.aoX = closestX;
        caster.aoZ = closestZ;
    }
    if (contact || caster.aoRemaining <= .0001f)
    {
        caster.aoPhase = AoField;
        caster.aoRemaining = 0.f;
        caster.aoExpireTick = tick + AoPersistentTicks;
    }
    if (contact)
    {
        caster.aoHitSerial = caster.aoLaunchSerial;
    }
    return contact;
}

inline void PullByAoField(const Actor &caster, Actor &target)
{
    if (caster.aoPhase != AoField || caster.health <= 0 || target.health <= 0)
    {
        return;
    }
    // Local pull targets the character controller's center and moves only horizontally.
    const float dx = caster.aoX - target.x, dz = caster.aoZ - target.z;
    const float distance = std::sqrt(dx * dx + dz * dz);
    if (distance <= .001f || distance > AoPullRadius ||
        std::abs(caster.aoY - (target.y + 1.f)) > AoPullRadius)
    {
        return;
    }
    const float move = std::min(distance, AoPullSpeed * Step);
    const float oldX = target.x, oldZ = target.z;
    target.x = std::clamp(target.x + dx / distance * move, -Limit, Limit);
    target.z = std::clamp(target.z + dz / distance * move, -Limit, Limit);
    target.vx += (target.x - oldX) / Step;
    target.vz += (target.z - oldZ) / Step;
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
