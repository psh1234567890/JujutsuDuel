#include "protocol.h"
#include "transport.h"
#include <array>
#include <chrono>
#include <csignal>
#include <cstdio>
#include <deque>
#include <fstream>
#include <iomanip>
#include <iostream>
#include <string>
#include <thread>
using Clock = std::chrono::steady_clock;

namespace
{
volatile std::sig_atomic_t running = 1;

void Stop(int)
{
    running = 0;
}

struct Player
{
    uint32_t connection = 0, highest = 0;
    bool ready = false;
    duel::Actor actor;
    std::deque<duel::Input> queue;
    Clock::time_point connected{}, lastMessage{}, rateWindow{};
    int rate = 0;
};

std::array<Player, 2> players;
uint32_t tick = 0;
uint32_t roundId = 0;
uint8_t phase = duel::Waiting, winner = 0, readyMask = 0;
std::ofstream trace;

void Log(const std::string &message)
{
    std::cout << message << std::endl;
}

void SendRoundState()
{
    duel::Writer w(duel::RoundState);
    w.put(roundId);
    w.put(phase);
    w.put(winner);
    w.put(readyMask);
    for (const auto &p : players)
    {
        w.put(static_cast<uint8_t>(p.ready ? p.actor.health : 0));
    }
    for (auto &p : players)
    {
        if (p.ready && !JD_Send(p.connection, w.bytes.data(), static_cast<int>(w.bytes.size()), 1))
        {
            Log("ROUND_STATE_SEND_FAILED id=" + std::to_string(&p - players.data() + 1));
        }
    }
}

void FinishRound(uint8_t victor)
{
    phase = duel::Finished;
    winner = victor;
    readyMask = 0;
    for (auto &p : players)
    {
        p.queue.clear();
    }
    SendRoundState();
    Log("RESULT round=" + std::to_string(roundId) + " winner=" + std::to_string(winner));
}

void StartRound()
{
    ++roundId;
    if (roundId == 0)
    {
        ++roundId;
    }
    phase = duel::Fighting;
    winner = readyMask = 0;
    for (size_t n = 0; n < players.size(); ++n)
    {
        auto &p = players[n];
        p.highest = 0;
        p.queue.clear();
        p.actor = duel::Actor{};
        p.actor.x = n == 0 ? -4.f : 4.f;
        p.actor.yaw = n == 0 ? 90.f : -90.f;
    }
    SendRoundState();
    Log("START round=" + std::to_string(roundId));
}

void Remove(Player &p)
{
    bool wasReady = p.ready;
    size_t id = &p - players.data();
    if (p.connection)
    {
        Log("DISCONNECTED id=" + std::to_string(&p - players.data() + 1));
        JD_Close(p.connection);
    }
    p = Player{};
    readyMask &= ~static_cast<uint8_t>(1u << id);
    if (wasReady && phase == duel::Fighting)
    {
        auto &other = players[1 - id];
        if (other.ready)
        {
            FinishRound(static_cast<uint8_t>(2 - id));
        }
        else
        {
            phase = duel::Waiting;
        }
    }
    if (!players[0].ready && !players[1].ready)
    {
        phase = duel::Waiting;
        winner = readyMask = 0;
    }
}

duel::Writer State()
{
    duel::Writer w(duel::Snapshot);
    w.put(tick);
    w.put(roundId);
    w.put(phase);
    w.put(winner);
    w.put(readyMask);
    uint8_t count = 0;
    for (auto &p : players)
    {
        if (p.ready)
        {
            ++count;
        }
    }
    w.put(count);
    for (size_t n = 0; n < players.size(); ++n)
    {
        auto &p = players[n];
        if (!p.ready)
        {
            continue;
        }
        w.put(static_cast<uint8_t>(n + 1));
        w.put(p.actor.lastInput);
        w.put(p.actor.x);
        w.put(p.actor.y);
        w.put(p.actor.z);
        w.put(p.actor.yaw);
        w.put(p.actor.vx);
        w.put(p.actor.vy);
        w.put(p.actor.vz);
        w.put(p.actor.stepHeight);
        w.put(p.actor.stepTicks);
        w.put(static_cast<uint8_t>(p.actor.health));
        w.put(static_cast<uint16_t>(p.actor.energy));
        w.put(p.actor.defense);
        w.put(p.actor.punchSerial);
        w.put(p.actor.cleaveSerial);
        w.put(p.actor.cleaveHitSerial);
        w.put(p.actor.aoSerial);
        w.put(p.actor.aoHitSerial);
        w.put(p.actor.aoPhase);
        w.put(p.actor.aoX);
        w.put(p.actor.aoY);
        w.put(p.actor.aoZ);
        // Phase-dependent final scalar: held/flying travel distance (m);
        // persistent field lifetime (s) for clients' visible pull ring.
        w.put(p.actor.aoPhase == duel::AoField
                  ? (p.actor.aoExpireTick > tick ? (p.actor.aoExpireTick - tick) * duel::Step : 0.f)
                  : p.actor.aoRemaining);
    }
    return w;
}

void Receive(Player &p, const uint8_t *data, int size)
{
    auto now = Clock::now();
    if (now - p.rateWindow >= std::chrono::seconds(1))
    {
        p.rateWindow = now;
        p.rate = 0;
    }
    if (++p.rate > duel::MaxMessagesPerSecond)
    {
        throw std::runtime_error("Rate limit");
    }
    duel::Reader r{data, static_cast<size_t>(size)};
    auto type = r.header();
    if (type == duel::Hello)
    {
        r.end();
        if (p.ready)
        {
            return;
        }
        p.ready = true;
        auto id = static_cast<uint8_t>(&p - players.data() + 1);
        p.actor.x = id == 1 ? -4.f : 4.f;
        p.actor.z = 0;
        p.actor.yaw = id == 1 ? 90.f : -90.f;
        duel::Writer w(duel::Welcome);
        w.put(id);
        w.put(tick);
        w.put(static_cast<uint32_t>(duel::TickRate));
        w.put(static_cast<uint32_t>(duel::SnapshotRate));
        w.put(duel::Speed);
        w.put(duel::Limit);
        w.put(roundId);
        w.put(phase);
        w.put(winner);
        if (!JD_Send(p.connection, w.bytes.data(), static_cast<int>(w.bytes.size()), 1))
        {
            throw std::runtime_error("Welcome send failed");
        }
        Log("READY id=" + std::to_string(id));
        if (players[0].ready && players[1].ready)
        {
            StartRound();
        }
        else
        {
            SendRoundState();
        }
    }
    else if (type == duel::Inputs && p.ready)
    {
        uint32_t inputRound = r.get<uint32_t>();
        int count = r.get<uint8_t>();
        if (count < 1 || count > duel::MaxBatch)
        {
            throw std::runtime_error("Input count");
        }
        std::array<duel::Input, duel::MaxBatch> batch{};
        for (int n = 0; n < count; ++n)
        {
            auto &input = batch[n];
            input.sequence = r.get<uint32_t>();
            input.x = r.get<float>();
            input.z = r.get<float>();
            input.yaw = r.get<float>();
            input.flags = r.get<uint8_t>();
            input.rangeSteps = r.get<int8_t>();
            if (!duel::Valid(input, &p == players.data()) || (n > 0 && input.sequence != batch[n - 1].sequence + 1))
            {
                throw std::runtime_error("Input range/order");
            }
        }
        r.end();
        if (inputRound != roundId || phase != duel::Fighting)
        {
            return; // Delayed commands from an earlier round cannot move the new round.
        }
        for (int n = 0; n < count; ++n)
        {
            auto input = batch[n];
            if (input.sequence <= p.highest)
            {
                continue; // resend deduplication
            }
            if (input.sequence != p.highest + 1 || p.queue.size() >= duel::MaxQueue)
            {
                break;
            }
            p.queue.push_back(input);
            p.highest = input.sequence;
        }
    }
    else if (type == duel::RestartReady && p.ready)
    {
        uint32_t requestedRound = r.get<uint32_t>();
        r.end();
        if (phase == duel::Finished && requestedRound == roundId)
        {
            readyMask |= static_cast<uint8_t>(1u << (&p - players.data()));
            SendRoundState();
            if (readyMask == 3)
            {
                StartRound();
            }
        }
    }
    else if (type == duel::Ping && p.ready)
    {
        auto nonce = r.get<uint32_t>();
        r.end();
        duel::Writer w(duel::Pong);
        w.put(nonce);
        JD_Send(p.connection, w.bytes.data(), static_cast<int>(w.bytes.size()), 0);
    }
    else
    {
        throw std::runtime_error("Unexpected message");
    }
    p.lastMessage = now;
}

bool PrivateBind(const std::string &s)
{
    unsigned a, b, c, d;
    char tail;
    if (sscanf_s(s.c_str(), "%u.%u.%u.%u%c", &a, &b, &c, &d, &tail, 1) != 4 || a > 255 || b > 255 || c > 255 || d > 255)
    {
        return false;
    }
    return a == 127 || a == 10 || (a == 192 && b == 168) || (a == 172 && b >= 16 && b <= 31);
}
} // namespace

int main(int argc, char **argv)
{
    try
    {
        std::string bind = "127.0.0.1", logPath;
        int port = 27888, seconds = 0;
        for (int i = 1; i < argc; ++i)
        {
            std::string arg = argv[i];
            if (i + 1 >= argc)
            {
                throw std::runtime_error("Option needs value");
            }
            if (arg == "--bind")
            {
                bind = argv[++i];
            }
            else if (arg == "--port")
            {
                port = std::stoi(argv[++i]);
            }
            else if (arg == "--trace")
            {
                logPath = argv[++i];
            }
            else if (arg == "--seconds")
            {
                seconds = std::stoi(argv[++i]);
            }
            else
            {
                throw std::runtime_error("Unknown option");
            }
        }
        if (!PrivateBind(bind) || port < 1024 || port > 65535 || seconds < 0)
        {
            throw std::runtime_error("Use a loopback/private IPv4 address and port 1024..65535");
        }
        if (!logPath.empty())
        {
            trace.open(logPath);
            if (!trace)
            {
                throw std::runtime_error("Cannot open trace");
            }
            trace << std::setprecision(9)
                  << "tick,id,lastInput,x,y,z,yaw,health,energy,defense,punchSerial,cleaveSerial,cleaveHitSerial\n";
        }
        if (!JD_Init() || !JD_Listen(bind.c_str(), port))
        {
            throw std::runtime_error("Transport init/bind failed");
        }
        std::signal(SIGINT, Stop);
        std::signal(SIGTERM, Stop);
        Log("LISTEN " + bind + ":" + std::to_string(port) + " tick=60 snapshot=20 capacity=2");
        auto started = Clock::now(), next = started;
        uint8_t buffer[1024];
        while (running && (seconds == 0 || Clock::now() - started < std::chrono::seconds(seconds)))
        {
            JD_Poll();
            uint32_t connection;
            int state;
            while (JD_NextEvent(&connection, &state))
            {
                auto found = std::find_if(players.begin(), players.end(),
                                          [&](const auto &p)
                                          {
                                              return p.connection == connection;
                                          });
                if (state == 1)
                {
                    auto slot = std::find_if(players.begin(), players.end(),
                                             [](const auto &p)
                                             {
                                                 return !p.connection;
                                             });
                    if (slot == players.end())
                    {
                        JD_Close(connection);
                        Log("REJECT room full");
                        continue;
                    }
                    slot->connection = connection;
                    slot->connected = slot->lastMessage = slot->rateWindow = Clock::now();
                }
                else
                {
                    if (found != players.end())
                    {
                        Remove(*found);
                    }
                    else
                    {
                        JD_Close(connection);
                    }
                }
            }
            for (int budget = 0; budget < 64; ++budget)
            {
                int size = JD_Receive(&connection, buffer, sizeof buffer);
                if (size == 0)
                {
                    break;
                }
                auto found = std::find_if(players.begin(), players.end(),
                                          [&](const auto &p)
                                          {
                                              return p.connection == connection;
                                          });
                if (found == players.end())
                {
                    if (size < 0)
                    {
                        break;
                    }
                    continue;
                }
                try
                {
                    if (size < 0)
                    {
                        throw std::runtime_error("Oversize/receive error");
                    }
                    Receive(*found, buffer, size);
                }
                catch (const std::exception &e)
                {
                    Log(std::string("REJECT ") + e.what());
                    Remove(*found);
                }
            }
            auto now = Clock::now();
            for (auto &p : players)
            {
                if (p.connection && (now - p.lastMessage > std::chrono::seconds(5) ||
                                     (!p.ready && now - p.connected > std::chrono::seconds(3))))
                {
                    Remove(p);
                }
            }
            // Exactly one command per player per authoritative tick. Client timestamps/dt/positions never drive
            // simulation.
            if (now >= next)
            {
                ++tick;
                for (auto &p : players)
                {
                    p.actor.vx = p.actor.vz = 0;
                    if (phase == duel::Fighting && p.ready)
                    {
                        duel::Input input{0, 0, 0, p.actor.yaw, 0};
                        if (!p.queue.empty())
                        {
                            input = p.queue.front();
                            p.queue.pop_front();
                        }
                        duel::Move(p.actor, input, &p == players.data());
                        duel::TickDefense(p.actor, input.flags, &p == players.data(), tick);
                        if (&p == players.data())
                        {
                            duel::AdjustAoRange(p.actor, input.rangeSteps);
                            const bool pressed = (input.flags & duel::AoFlag) != 0;
                            if (pressed && !p.actor.aoPressed)
                            {
                                duel::StartAo(p.actor, tick);
                            }
                            p.actor.aoPressed = pressed;
                        }
                        if (&p == players.data() + 1 && (input.flags & duel::CleaveFlag))
                        {
                            duel::StartCleave(p.actor, tick);
                        }
                        if ((input.flags & duel::PunchFlag) && (input.flags & (duel::CleaveFlag | duel::AoFlag)) == 0)
                        {
                            duel::StartPunch(p.actor, tick);
                        }
                    }
                }
                if (phase == duel::Fighting)
                {
                    bool hit[2]{};
                    bool cleaveHit[2]{};
                    bool aoHit[2]{};
                    for (size_t id = 0; id < 2; ++id)
                    {
                        auto &attacker = players[id].actor;
                        if (attacker.impactTick == tick)
                        {
                            attacker.impactTick = 0;
                            hit[id] = duel::PunchInRange(attacker, players[1 - id].actor);
                        }
                        if (id == 0)
                        {
                            aoHit[id] = duel::TickAo(attacker, players[1].actor, tick);
                        }
                        if (attacker.cleaveImpactTick == tick)
                        {
                            attacker.cleaveImpactTick = 0;
                            const auto &target = players[1 - id].actor;
                            cleaveHit[id] =
                                duel::CleaveInRange(attacker, target) && (target.defense & duel::InfinityActive) == 0;
                        }
                    }
                    for (size_t id = 0; id < 2; ++id)
                    {
                        if (hit[id])
                        {
                            if (!duel::BlocksPunch(players[id].actor, players[1 - id].actor))
                            {
                                players[1 - id].actor.health =
                                    std::max(0, players[1 - id].actor.health - duel::PunchDamage);
                            }
                        }
                        if (aoHit[id])
                        {
                            players[1 - id].actor.health =
                                std::max(0, players[1 - id].actor.health - duel::AoDamage);
                        }
                        if (cleaveHit[id])
                        {
                            auto &attacker = players[id].actor;
                            attacker.cleaveHitSerial = attacker.cleaveSerial;
                            players[1 - id].actor.health =
                                std::max(0, players[1 - id].actor.health - duel::CleaveDamage);
                        }
                    }
                    duel::PullByAoField(players[0].actor, players[1].actor);
                    if (players[0].actor.health == 0 || players[1].actor.health == 0)
                    {
                        FinishRound(players[0].actor.health > 0 ? 1 : players[1].actor.health > 0 ? 2 : 0);
                    }
                }
                if (tick % (duel::TickRate / duel::SnapshotRate) == 0)
                {
                    auto w = State();
                    for (size_t id = 0; id < players.size(); ++id)
                    {
                        auto &p = players[id];
                        if (!p.ready)
                        {
                            continue;
                        }
                        JD_Send(p.connection, w.bytes.data(), static_cast<int>(w.bytes.size()), 0);
                        if (trace)
                        {
                            trace << tick << ',' << id + 1 << ',' << p.actor.lastInput << ',' << p.actor.x << ','
                                  << p.actor.y << ',' << p.actor.z << ',' << p.actor.yaw << ',' << p.actor.health << ','
                                  << p.actor.energy << ',' << static_cast<int>(p.actor.defense) << ','
                                  << p.actor.punchSerial << ',' << p.actor.cleaveSerial << ','
                                  << p.actor.cleaveHitSerial << '\n';
                        }
                    }
                }
                next +=
                    std::chrono::duration_cast<Clock::duration>(std::chrono::duration<double>(1.0 / duel::TickRate));
                if (now - next > std::chrono::milliseconds(100))
                {
                    next = now; // bounded catch-up after a stall
                }
            }
            std::this_thread::sleep_for(std::chrono::milliseconds(1));
        }
        for (auto &p : players)
        {
            Remove(p);
        }
        JD_Shutdown();
        Log("STOPPED");
        return 0;
    }
    catch (const std::exception &e)
    {
        std::cerr << "ERROR " << e.what() << std::endl;
        JD_Shutdown();
        return 1;
    }
}
