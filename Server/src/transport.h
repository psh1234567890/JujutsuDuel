#pragma once
#include <cstdint>
#ifdef JUJUTSU_NET_EXPORTS
#define JD_API extern "C" __declspec(dllexport)
#else
#define JD_API extern "C" __declspec(dllimport)
#endif
// Narrow C ABI: no Steam structs, callbacks, ownership or C++ types cross into C#.
JD_API int JD_Init();
JD_API uint32_t JD_Listen(const char *address, int port);
JD_API uint32_t JD_Connect(const char *address, int port);
JD_API void JD_Poll();
JD_API int JD_NextEvent(uint32_t *connection, int *state);
JD_API int JD_Receive(uint32_t *connection, void *data, int capacity);
JD_API int JD_Send(uint32_t connection, const void *data, int length, int reliable);
JD_API void JD_Close(uint32_t connection);
JD_API void JD_Shutdown();
JD_API int JD_Version();
