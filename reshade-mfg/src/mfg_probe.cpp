#include "mfg_builtin.hpp"
#include <atomic>
#include <chrono>
#include <cstdio>
#include <mutex>
#include <string>
#include <vector>
#define NAME        mfg_probe_name
#define DESCRIPTION mfg_probe_description
#define DllMain     mfg_probe_main
#include "probe/probe.cpp"
