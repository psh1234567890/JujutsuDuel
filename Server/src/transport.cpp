#include "transport.h"
#include <cstring>
#include <deque>
#include <steam/isteamnetworkingutils.h>
#include <steam/steamnetworkingsockets.h>
#include <utility>

namespace
{
ISteamNetworkingSockets *sockets = nullptr;
HSteamListenSocket listener = k_HSteamListenSocket_Invalid;
HSteamNetPollGroup group = k_HSteamNetPollGroup_Invalid;
std::deque<std::pair<uint32_t, int>> events;

void Status(SteamNetConnectionStatusChangedCallback_t *info)
{
    auto connection = info->m_hConn;
    auto state = info->m_info.m_eState;
    if (state == k_ESteamNetworkingConnectionState_Connecting && info->m_info.m_hListenSocket)
    {
        if (events.size() >= 32 || sockets->AcceptConnection(connection) != k_EResultOK)
        {
            sockets->CloseConnection(connection, 0, "Busy", false);
            return;
        }
        sockets->SetConnectionPollGroup(connection, group);
    }
    if (state == k_ESteamNetworkingConnectionState_Connected ||
        state == k_ESteamNetworkingConnectionState_ClosedByPeer ||
        state == k_ESteamNetworkingConnectionState_ProblemDetectedLocally)
    {
        if (events.size() < 64)
        {
            events.emplace_back(connection, state == k_ESteamNetworkingConnectionState_Connected ? 1 : 2);
        }
        else
        {
            sockets->CloseConnection(connection, 0, "Event limit", false);
        }
    }
}

bool Address(const char *text, int port, SteamNetworkingIPAddr &address)
{
    address.Clear();
    if (!text || port < 1024 || port > 65535 || !address.ParseString(text))
    {
        return false;
    }
    address.m_port = static_cast<uint16_t>(port);
    return true;
}
} // namespace

int JD_Init()
{
    if (sockets)
    {
        return 1;
    }
    SteamDatagramErrMsg error;
    if (!GameNetworkingSockets_Init(nullptr, error))
    {
        return 0;
    }
    sockets = SteamNetworkingSockets();
    group = sockets->CreatePollGroup();
    SteamNetworkingUtils()->SetGlobalCallback_SteamNetConnectionStatusChanged(Status);
    return group != k_HSteamNetPollGroup_Invalid ? 1 : 0;
}

uint32_t JD_Listen(const char *text, int port)
{
    SteamNetworkingIPAddr address;
    if (!sockets || listener || !Address(text, port, address))
    {
        return 0;
    }
    listener = sockets->CreateListenSocketIP(address, 0, nullptr);
    return listener;
}

uint32_t JD_Connect(const char *text, int port)
{
    SteamNetworkingIPAddr address;
    if (!sockets || !Address(text, port, address))
    {
        return 0;
    }
    auto connection = sockets->ConnectByIPAddress(address, 0, nullptr);
    if (connection)
    {
        sockets->SetConnectionPollGroup(connection, group);
    }
    return connection;
}

void JD_Poll()
{
    if (sockets)
    {
        sockets->RunCallbacks();
    }
}

int JD_NextEvent(uint32_t *connection, int *state)
{
    if (!connection || !state || events.empty())
    {
        return 0;
    }
    *connection = events.front().first;
    *state = events.front().second;
    events.pop_front();
    return 1;
}

int JD_Receive(uint32_t *connection, void *data, int capacity)
{
    if (!sockets || !connection || !data || capacity < 1)
    {
        return -1;
    }
    SteamNetworkingMessage_t *message = nullptr;
    int received = sockets->ReceiveMessagesOnPollGroup(group, &message, 1);
    if (received <= 0)
    {
        return received;
    }
    *connection = message->m_conn;
    int size = message->m_cbSize;
    if (size > capacity || size > 1024)
    {
        message->Release();
        return -2;
    }
    memcpy(data, message->m_pData, size);
    message->Release();
    return size;
}

int JD_Send(uint32_t connection, const void *data, int length, int reliable)
{
    if (!sockets || !connection || !data || length < 1 || length > 1024)
    {
        return 0;
    }
    int flags = reliable ? k_nSteamNetworkingSend_ReliableNoNagle : k_nSteamNetworkingSend_UnreliableNoNagle;
    return sockets->SendMessageToConnection(connection, data, static_cast<uint32_t>(length), flags, nullptr) ==
           k_EResultOK;
}

void JD_Close(uint32_t connection)
{
    if (sockets && connection)
    {
        sockets->CloseConnection(connection, 0, "Disconnected", false);
    }
}

void JD_Shutdown()
{
    if (!sockets)
    {
        return;
    }
    if (listener)
    {
        sockets->CloseListenSocket(listener);
    }
    sockets->DestroyPollGroup(group);
    GameNetworkingSockets_Kill();
    sockets = nullptr;
    listener = 0;
    group = 0;
    events.clear();
}

int JD_Version()
{
    return 1;
}
