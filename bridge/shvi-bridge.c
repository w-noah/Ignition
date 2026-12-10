/*
 * shvi-bridge.asi: a VISE plugin that starts plugins made for hosted ScriptHook VI (ones that export
 * shvi_plugin_load, like rdtg's NativeSettings.asi), so they load through VISE and go off with it.
 *
 * ScriptHook VI loads such plugins from <game>\shvi\plugins\. Ignition puts them in bin\plugins\shvi\ instead, where
 * VISE loads nothing by itself, and this plugin in bin\plugins\. VISE loads its plugins once the game is mapped, and
 * this one then loads every .asi in plugins\shvi\ and calls its shvi_plugin_load with the table ScriptHook VI gives:
 * a log, the game's name and build (its PE timestamp) and whether plugins are blocked (never, here).
 *
 * A plugin may keep the table's functions until the game closes, so this one stays loaded (pinned). What it logs
 * after init goes to the debugger: VISE's host table is only used while VISE is calling in.
 *
 * Only the few pieces of VISE's C ABI (sdk/include/vise.h, ABI 1.x, MIT) this needs are declared here.
 * Build: build.cmd beside this file (MSVC, x64).
 */
#define WIN32_LEAN_AND_MEAN
#define PSAPI_VERSION 2
#include <windows.h>
#include <psapi.h>
#include <stdint.h>
#include <stddef.h>

typedef enum { VISE_OK = 0, VISE_ERR_INVALID_ARG = 1, VISE_ERR_ABI_MISMATCH = 2 } vise_status_t;
typedef struct { const char *data; size_t len; } vise_str_view_t;
typedef enum { VISE_LOG_INFO = 2, VISE_LOG_WARN = 3, VISE_LOG_ERROR = 4 } vise_log_level_t;

typedef struct vise_host_api_v1 {
    uint32_t size;
    uint16_t abi_major;
    uint16_t abi_minor;
    void *ctx;
    void (__cdecl *log)(void *ctx, vise_log_level_t level, vise_str_view_t message);
    /* the rest of the table isn't used */
} vise_host_api_v1;

typedef struct vise_plugin_info_v1 {
    uint32_t size;
    uint16_t abi_major;
    uint16_t abi_minor;
    vise_str_view_t name, version, author;
} vise_plugin_info_v1;

/* ScriptHook VI's table for a hosted plugin, version 1 */
typedef struct shvi_api {
    uint32_t size;
    uint16_t major;
    uint16_t minor;
    void (__cdecl *log)(const char *message);
    const char *(__cdecl *game_name)(void);
    uint32_t (__cdecl *game_build)(void);
    int32_t (__cdecl *blocked)(void);
} shvi_api;
typedef char shvi_api_is_0x28[sizeof(shvi_api) == 0x28 ? 1 : -1];

typedef int32_t (__cdecl *shvi_load_fn)(const shvi_api *api);
typedef void (__cdecl *shvi_unload_fn)(void);

#define MAX_PLUGINS 32
static const vise_host_api_v1 *g_host; /* only while VISE is calling in */
static shvi_unload_fn g_unload[MAX_PLUGINS];
static int g_unloads;
static uint32_t g_build;

static vise_str_view_t view(const char *s) { vise_str_view_t v = { s, (size_t)lstrlenA(s) }; return v; }

static void say(vise_log_level_t level, const char *s)
{
    if (g_host && g_host->log) g_host->log(g_host->ctx, level, view(s));
    else { OutputDebugStringA(s); OutputDebugStringA("\n"); }
}

/* "shvi-bridge: <what> <file name> (<code>)" */
static void say_file(vise_log_level_t level, const char *what, const WCHAR *file, const char *code_name, int64_t code)
{
    char buf[MAX_PATH * 3 + 160], name[MAX_PATH * 3], num[24];
    int i = (int)sizeof num - 1, negative = code < 0;
    uint64_t n = negative ? (uint64_t)-code : (uint64_t)code;
    name[0] = 0;
    WideCharToMultiByte(CP_UTF8, 0, file, -1, name, sizeof name, NULL, NULL);
    lstrcpyA(buf, "shvi-bridge: ");
    lstrcatA(buf, what);
    lstrcatA(buf, " ");
    lstrcatA(buf, name);
    if (code_name)
    {
        num[i] = 0;
        do { num[--i] = (char)('0' + n % 10); n /= 10; } while (n && i > 1);
        if (negative) num[--i] = '-';
        lstrcatA(buf, " (");
        lstrcatA(buf, code_name);
        lstrcatA(buf, " ");
        lstrcatA(buf, num + i);
        lstrcatA(buf, ")");
    }
    say(level, buf);
}

/* ---- the table's functions */
static void __cdecl api_log(const char *message) { if (message) say(VISE_LOG_INFO, message); }
static const char *__cdecl api_game_name(void) { return "Grand Theft Auto VI"; }
static uint32_t __cdecl api_game_build(void) { return g_build; }
static int32_t __cdecl api_blocked(void) { return 0; }

static const shvi_api g_api = { sizeof(shvi_api), 1, 0, api_log, api_game_name, api_game_build, api_blocked };

/* Whether a module's file name is the game's: its own exe, or the copy larp maps ("larp-image-<hash>.dll", with a
 * fork's own name in front in some). */
static BOOL is_game(const WCHAR *path)
{
    const WCHAR *name = path;
    for (const WCHAR *c = path; *c; c++) if (*c == L'\\' || *c == L'/') name = c + 1;
    if (lstrcmpiW(name, L"game_scarlett_master.exe") == 0) return TRUE;
    for (const WCHAR *c = name; *c; c++)
        if (CompareStringOrdinal(c, lstrlenW(c) < 7 ? lstrlenW(c) : 7, L"-image-", 7, TRUE) == CSTR_EQUAL) return TRUE;
    return FALSE;
}

/* The game's build as ScriptHook VI gives it: the timestamp in its PE header. 0 when the game isn't found. */
static uint32_t find_build(void)
{
    static HMODULE modules[2048];
    WCHAR path[MAX_PATH * 2];
    DWORD bytes = 0, count;
    if (!EnumProcessModules(GetCurrentProcess(), modules, sizeof modules, &bytes)) return 0;
    if (bytes > sizeof modules) bytes = sizeof modules;
    count = bytes / sizeof(HMODULE);
    for (DWORD i = 0; i < count; i++)
    {
        DWORD n = GetModuleFileNameW(modules[i], path, MAX_PATH * 2);
        if (n == 0 || n >= MAX_PATH * 2 || !is_game(path)) continue;
        const IMAGE_DOS_HEADER *dos = (const IMAGE_DOS_HEADER *)modules[i];
        if (dos->e_magic != IMAGE_DOS_SIGNATURE) continue;
        const IMAGE_NT_HEADERS64 *nt = (const IMAGE_NT_HEADERS64 *)((const BYTE *)modules[i] + dos->e_lfanew);
        if (nt->Signature == IMAGE_NT_SIGNATURE) return nt->FileHeader.TimeDateStamp;
    }
    return 0;
}

/* <larp>\bin\plugins\NNN-shvi-bridge.asi -> <larp>\bin\plugins\shvi, in dir (MAX_PATH wide); keeps this plugin loaded */
static BOOL find_plugins(WCHAR *dir)
{
    HMODULE self = NULL;
    if (!GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_PIN,
                            (LPCWSTR)(void *)&find_plugins, &self)) return FALSE;
    DWORD n = GetModuleFileNameW(self, dir, MAX_PATH);
    if (n == 0 || n >= MAX_PATH) return FALSE;
    WCHAR *cut = NULL;
    for (WCHAR *c = dir; *c; c++) if (*c == L'\\' || *c == L'/') cut = c;
    if (!cut) return FALSE;
    *cut = 0;
    if (lstrlenW(dir) + 6 >= MAX_PATH) return FALSE;
    lstrcatW(dir, L"\\shvi");
    return TRUE;
}

static void load_all(const WCHAR *dir)
{
    WCHAR pattern[MAX_PATH], path[MAX_PATH];
    WIN32_FIND_DATAW fd;
    if (lstrlenW(dir) + 7 >= MAX_PATH) return;
    lstrcpyW(pattern, dir);
    lstrcatW(pattern, L"\\*.asi");
    HANDLE h = FindFirstFileW(pattern, &fd);
    if (h == INVALID_HANDLE_VALUE) { say_file(VISE_LOG_WARN, "no plugins in", dir, NULL, 0); return; }
    do
    {
        if (fd.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) continue;
        if (lstrlenW(dir) + 1 + lstrlenW(fd.cFileName) >= MAX_PATH) continue;
        lstrcpyW(path, dir);
        lstrcatW(path, L"\\");
        lstrcatW(path, fd.cFileName);
        HMODULE mod = LoadLibraryExW(path, NULL, LOAD_WITH_ALTERED_SEARCH_PATH);
        if (!mod) { say_file(VISE_LOG_ERROR, "could not load", fd.cFileName, "error", GetLastError()); continue; }
        shvi_load_fn load = (shvi_load_fn)(void *)GetProcAddress(mod, "shvi_plugin_load");
        if (!load) { say_file(VISE_LOG_ERROR, "not a ScriptHook VI plugin:", fd.cFileName, NULL, 0); FreeLibrary(mod); continue; }
        int32_t result = load(&g_api);
        if (result != 0) { say_file(VISE_LOG_ERROR, "the plugin refused to start:", fd.cFileName, "code", result); continue; }
        shvi_unload_fn unload = (shvi_unload_fn)(void *)GetProcAddress(mod, "shvi_plugin_unload");
        if (unload && g_unloads < MAX_PLUGINS) g_unload[g_unloads++] = unload;
        say_file(VISE_LOG_INFO, "started", fd.cFileName, NULL, 0);
    } while (FindNextFileW(h, &fd));
    FindClose(h);
}

__declspec(dllexport) vise_status_t __cdecl vise_plugin_init(const vise_host_api_v1 *host, vise_plugin_info_v1 *info)
{
    WCHAR dir[MAX_PATH];
    if (!host || !info || host->size < sizeof(vise_host_api_v1)) return VISE_ERR_INVALID_ARG;
    if (host->abi_major != 1) return VISE_ERR_ABI_MISMATCH;
    /* VISE zeroes this and turns away (and unloads) a plugin whose size is too small: every field is filled */
    info->size = (uint32_t)sizeof(vise_plugin_info_v1);
    info->abi_major = 1;
    info->abi_minor = 1;
    info->name = view("shvi-bridge");
    info->version = view("1.0.0");
    info->author = view("Ignition");

    g_host = host;
    g_build = find_build();
    if (!g_build) say(VISE_LOG_WARN, "shvi-bridge: the game isn't mapped yet, so its build is unknown");
    if (find_plugins(dir)) load_all(dir);
    else say(VISE_LOG_ERROR, "shvi-bridge: could not work out the plugins folder");
    g_host = NULL; /* the host table is only used while VISE is calling in */
    return VISE_OK;
}

__declspec(dllexport) void __cdecl vise_plugin_shutdown(const vise_host_api_v1 *host)
{
    (void)host;
    while (g_unloads > 0) g_unload[--g_unloads]();
}

BOOL WINAPI DllMain(HINSTANCE h, DWORD reason, LPVOID reserved)
{
    (void)reserved;
    if (reason == DLL_PROCESS_ATTACH) DisableThreadLibraryCalls(h);
    return TRUE;
}
