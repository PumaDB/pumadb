/* Timing adapter for diagnostic helpers only; the SQLite source is unchanged. */
#ifndef PUMADB_BENCHMARK_CLOCK_H
#define PUMADB_BENCHMARK_CLOCK_H
#ifdef _WIN32
#include <windows.h>
#include <stdint.h>
#include <time.h>
static uint64_t puma_bench_uptime_ns(void){
  LARGE_INTEGER counter, frequency;
  QueryPerformanceCounter(&counter);
  QueryPerformanceFrequency(&frequency);
  return (uint64_t)(counter.QuadPart / frequency.QuadPart) * 1000000000ULL
      + (uint64_t)(counter.QuadPart % frequency.QuadPart) * 1000000000ULL / frequency.QuadPart;
}
static int puma_bench_clock_gettime(struct timespec *result){
  uint64_t ns=puma_bench_uptime_ns();
  result->tv_sec=(time_t)(ns/1000000000ULL);
  result->tv_nsec=(long)(ns%1000000000ULL);
  return 0;
}
/* Do not depend on an optional MinGW POSIX clock DLL. All helper uses are
** monotonic elapsed-time measurements, backed by QPC on Windows. */
#define clock_gettime(clock_id, result) puma_bench_clock_gettime(result)
#elif defined(__APPLE__)
#include <time.h>
#define puma_bench_uptime_ns() clock_gettime_nsec_np(CLOCK_UPTIME_RAW)
#else
#include <stdint.h>
#include <time.h>
static uint64_t puma_bench_uptime_ns(void){
  struct timespec value;
  clock_gettime(CLOCK_MONOTONIC, &value);
  return (uint64_t)value.tv_sec * 1000000000ULL + (uint64_t)value.tv_nsec;
}
#endif
#endif
