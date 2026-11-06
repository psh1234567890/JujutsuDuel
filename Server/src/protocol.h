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
constexpr uint16_t Version = 1;
constexpr float Limit = ArenaHalf - Radius;
constexpr float Step = 1.f / TickRate;
constexpr int MaxBatch = 8, MaxQueue = 32, MaxMessagesPerSecond = 180;
enum Type : uint8_t
{
    Hello = 1,
    Welcome = 2,
    Inputs = 3,
    Snapshot = 4,
    Ping = 5,
    Pong = 6
};
struct Input
{
    uint32_t sequence;
    float x, z, yaw;
};
struct Actor
{
    float x = 0, z = 0, yaw = 0, vx = 0, vz = 0;
    uint32_t lastInput = 0;
};
inline float Wrap(float angle)
{
    return angle - 360.f * std::floor((angle + 180.f) / 360.f);
}
inline bool Valid(const Input &i)
{
    return i.sequence > 0 && std::isfinite(i.x) && std::isfinite(i.z) && std::isfinite(i.yaw) && std::abs(i.x) <= 1.f &&
           std::abs(i.z) <= 1.f && std::abs(i.yaw) <= 180.f;
}
inline void Move(Actor &a, const Input &i)
{
    float magnitude = std::sqrt(i.x * i.x + i.z * i.z), scale = std::max(1.f, magnitude);
    float oldX = a.x, oldZ = a.z;
    a.x = std::clamp(a.x + i.x / scale * Speed * Step, -Limit, Limit);
    a.z = std::clamp(a.z + i.z / scale * Speed * Step, -Limit, Limit);
    a.vx = (a.x - oldX) / Step;
    a.vz = (a.z - oldZ) / Step;
    a.yaw = Wrap(a.yaw + std::clamp(Wrap(i.yaw - a.yaw), -TurnSpeed * Step, TurnSpeed * Step));
    a.lastInput = i.sequence;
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
            throw std::runtime_error("Truncated message");
        T v;
        memcpy(&v, bytes + offset, sizeof(T));
        offset += sizeof(T);
        return v;
    }
    Type header()
    {
        if (get<uint32_t>() != Magic || get<uint16_t>() != Version)
            throw std::runtime_error("Protocol mismatch");
        auto type = static_cast<Type>(get<uint8_t>());
        if (get<uint8_t>() != 0)
            throw std::runtime_error("Reserved flags");
        return type;
    }
    void end()
    {
        if (offset != length)
            throw std::runtime_error("Message length");
    }
};
} // namespace duel
