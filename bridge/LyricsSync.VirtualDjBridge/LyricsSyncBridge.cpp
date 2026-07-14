#include "vdjDsp8.h"

#include <atomic>
#include <chrono>
#include <cstdio>
#include <sstream>
#include <string>
#include <thread>
#include <vector>

namespace
{
    const int MaxDecks = 8;
    const int PollMs = 100;

    struct DeckSnapshot
    {
        int deck = 0;
        std::string artist;
        std::string title;
        std::string album;
        std::string filepath;
        double positionMs = 0.0;
        double positionRatio = 0.0;
        double durationSeconds = 0.0;
        bool isPlaying = false;
        bool isLooping = false;
    };

    long long UnixNowMs()
    {
        using namespace std::chrono;
        return duration_cast<milliseconds>(system_clock::now().time_since_epoch()).count();
    }

    std::wstring Combine(const std::wstring& left, const std::wstring& right)
    {
        if (left.empty())
        {
            return right;
        }

        if (left[left.size() - 1] == L'\\')
        {
            return left + right;
        }

        return left + L"\\" + right;
    }

    std::wstring GetBridgeDirectory()
    {
        wchar_t localAppData[MAX_PATH] = {};
        const DWORD length = GetEnvironmentVariableW(L"LOCALAPPDATA", localAppData, MAX_PATH);
        std::wstring root = length > 0 ? std::wstring(localAppData, length) : L".";

        const std::wstring appDirectory = Combine(root, L"LyricsSync");
        const std::wstring bridgeDirectory = Combine(appDirectory, L"VirtualDjBridge");
        CreateDirectoryW(appDirectory.c_str(), nullptr);
        CreateDirectoryW(bridgeDirectory.c_str(), nullptr);
        return bridgeDirectory;
    }

    std::string JsonEscape(const std::string& value)
    {
        std::ostringstream escaped;

        for (std::string::const_iterator it = value.begin(); it != value.end(); ++it)
        {
            const unsigned char ch = static_cast<unsigned char>(*it);
            switch (ch)
            {
            case '\\':
                escaped << "\\\\";
                break;
            case '"':
                escaped << "\\\"";
                break;
            case '\b':
                escaped << "\\b";
                break;
            case '\f':
                escaped << "\\f";
                break;
            case '\n':
                escaped << "\\n";
                break;
            case '\r':
                escaped << "\\r";
                break;
            case '\t':
                escaped << "\\t";
                break;
            default:
                if (ch < 0x20)
                {
                    const char* hex = "0123456789abcdef";
                    escaped << "\\u00" << hex[(ch >> 4) & 0x0f] << hex[ch & 0x0f];
                }
                else
                {
                    escaped << static_cast<char>(ch);
                }
                break;
            }
        }

        return escaped.str();
    }

    bool WriteUtf8File(const std::wstring& path, const std::string& content)
    {
        FILE* file = nullptr;
        if (_wfopen_s(&file, path.c_str(), L"wb") != 0 || file == nullptr)
        {
            return false;
        }

        const size_t written = fwrite(content.data(), 1, content.size(), file);
        fclose(file);
        return written == content.size();
    }

    void WriteDiagnosticFile(const wchar_t* fileName, const std::string& content)
    {
        WriteUtf8File(Combine(GetBridgeDirectory(), fileName), content);
    }

    std::string ToJson(const std::vector<DeckSnapshot>& decks, int activeDeck, int defaultDeck, int deckCount)
    {
        std::ostringstream json;
        json.setf(std::ios::fixed);
        json.precision(3);

        json << "{";
        json << "\"version\":1,";
        json << "\"generatedAtUnixMs\":" << UnixNowMs() << ",";
        json << "\"activeDeck\":" << activeDeck << ",";
        json << "\"defaultDeck\":" << defaultDeck << ",";
        json << "\"deckCount\":" << deckCount << ",";
        json << "\"decks\":[";

        for (size_t index = 0; index < decks.size(); ++index)
        {
            const DeckSnapshot& deck = decks[index];
            if (index > 0)
            {
                json << ",";
            }

            json << "{";
            json << "\"deck\":" << deck.deck << ",";
            json << "\"artist\":\"" << JsonEscape(deck.artist) << "\",";
            json << "\"title\":\"" << JsonEscape(deck.title) << "\",";
            json << "\"album\":\"" << JsonEscape(deck.album) << "\",";
            json << "\"filepath\":\"" << JsonEscape(deck.filepath) << "\",";
            json << "\"positionMs\":" << deck.positionMs << ",";
            json << "\"positionRatio\":" << deck.positionRatio << ",";
            json << "\"durationSeconds\":" << deck.durationSeconds << ",";
            json << "\"isPlaying\":" << (deck.isPlaying ? "true" : "false") << ",";
            json << "\"isLooping\":" << (deck.isLooping ? "true" : "false");
            json << "}";
        }

        json << "]}";
        return json.str();
    }
}

BOOL APIENTRY DllMain(HMODULE module, DWORD reason, LPVOID reserved)
{
    if (reason == DLL_PROCESS_ATTACH)
    {
        DisableThreadLibraryCalls(module);
        WriteDiagnosticFile(L"module-loaded.txt", "LyricsSync Bridge DLL loaded into process.\n");
    }

    return TRUE;
}

class LyricsSyncBridgeWorker
{
public:
    LyricsSyncBridgeWorker()
        : plugin(nullptr), running(false)
    {
    }

    void Start(IVdjPlugin8* owner, const char* reason)
    {
        if (owner == nullptr || running.load())
        {
            return;
        }

        plugin = owner;
        WriteDiagnosticFile(L"worker-started.txt", reason == nullptr ? "LyricsSync Bridge worker started.\n" : reason);
        running = true;
        worker = std::thread(&LyricsSyncBridgeWorker::Run, this);
    }

    void Stop()
    {
        running = false;
        if (worker.joinable())
        {
            worker.join();
        }

        plugin = nullptr;
    }

    ~LyricsSyncBridgeWorker()
    {
        Stop();
    }

private:
    IVdjPlugin8* plugin;
    std::atomic<bool> running;
    std::thread worker;

    void Run()
    {
        const std::wstring directory = GetBridgeDirectory();
        const std::wstring tempPath = Combine(directory, L"state.tmp");
        const std::wstring statePath = Combine(directory, L"state.json");

        while (running.load())
        {
            const int activeDeck = static_cast<int>(QueryNumber("get_activedeck"));
            const int defaultDeck = static_cast<int>(QueryNumber("get_defaultdeck"));
            int deckCount = static_cast<int>(QueryNumber("get_decks"));
            if (deckCount <= 0 || deckCount > MaxDecks)
            {
                deckCount = 2;
            }

            const int normalizedActiveDeck = activeDeck > 0 && activeDeck <= deckCount ? activeDeck : 0;
            const int normalizedDefaultDeck = defaultDeck > 0 && defaultDeck <= deckCount ? defaultDeck : 0;

            std::vector<DeckSnapshot> decks;
            decks.reserve(deckCount);

            for (int deck = 1; deck <= deckCount; ++deck)
            {
                decks.push_back(ReadDeck(deck));
            }

            const std::string json = ToJson(decks, normalizedActiveDeck, normalizedDefaultDeck, deckCount);
            if (WriteUtf8File(tempPath, json))
            {
                MoveFileExW(tempPath.c_str(), statePath.c_str(), MOVEFILE_REPLACE_EXISTING | MOVEFILE_WRITE_THROUGH);
            }

            std::this_thread::sleep_for(std::chrono::milliseconds(PollMs));
        }
    }

    DeckSnapshot ReadDeck(int deck)
    {
        DeckSnapshot snapshot;
        snapshot.deck = deck;

        const std::string prefix = "deck " + std::to_string(deck) + " ";
        snapshot.artist = QueryString(prefix + "get_artist");
        snapshot.title = QueryString(prefix + "get_title_remix");
        if (snapshot.title.empty())
        {
            snapshot.title = QueryString(prefix + "get_title");
        }
        snapshot.album = QueryString(prefix + "get_album");
        snapshot.filepath = QueryString(prefix + "get_filepath");
        snapshot.positionMs = QueryNumber(prefix + "get_time_ms 1000");
        snapshot.positionRatio = QueryNumber(prefix + "get_position");
        snapshot.durationSeconds = QueryNumber(prefix + "get_songlength");
        snapshot.isPlaying = QueryNumber(prefix + "play ? 1 : 0") >= 0.5;
        snapshot.isLooping = QueryNumber(prefix + "loop ? 1 : 0") >= 0.5;

        if (snapshot.positionRatio > 1.0 && snapshot.positionRatio <= 100.0)
        {
            snapshot.positionRatio /= 100.0;
        }

        if (snapshot.durationSeconds > 0.0 && snapshot.positionRatio > 0.0)
        {
            snapshot.positionMs = snapshot.positionRatio * snapshot.durationSeconds * 1000.0;
        }

        return snapshot;
    }

    double QueryNumber(const std::string& command)
    {
        if (plugin == nullptr || plugin->cb == nullptr)
        {
            return 0.0;
        }

        double result = 0.0;
        const HRESULT hr = plugin->GetInfo(command.c_str(), &result);
        return SUCCEEDED(hr) ? result : 0.0;
    }

    std::string QueryString(const std::string& command)
    {
        if (plugin == nullptr || plugin->cb == nullptr)
        {
            return std::string();
        }

        char buffer[2048] = {};
        const HRESULT hr = plugin->GetStringInfo(command.c_str(), buffer, sizeof(buffer));
        return SUCCEEDED(hr) ? std::string(buffer) : std::string();
    }
};

class LyricsSyncBridgeBasicPlugin : public IVdjPlugin8
{
public:
    LyricsSyncBridgeBasicPlugin()
        : exportEnabled(1)
    {
    }

    HRESULT VDJ_API OnLoad() override
    {
        WriteDiagnosticFile(L"plugin-basic-loaded.txt", "LyricsSync Bridge Basic OnLoad reached.\n");
        DeclareParameterSwitch(&exportEnabled, 0, "Export Live State", "Export", true);
        worker.Start(this, "LyricsSync Bridge basic worker started.\n");
        return S_OK;
    }

    HRESULT VDJ_API OnGetPluginInfo(TVdjPluginInfo8* info) override
    {
        if (info == nullptr)
        {
            return E_FAIL;
        }

        info->PluginName = "LyricsSync Bridge";
        info->Author = "Kosta / Codex";
        info->Description = "Exports live VirtualDJ deck position for LyricsSync";
        info->Version = "1.0";
        info->Bitmap = nullptr;
        info->Flags = 0;
        return S_OK;
    }

    HRESULT VDJ_API OnGetUserInterface(TVdjPluginInterface8* pluginInterface) override
    {
        if (pluginInterface == nullptr)
        {
            return E_FAIL;
        }

        pluginInterface->Type = VDJINTERFACE_DEFAULT;
        return S_OK;
    }

    ULONG VDJ_API Release() override
    {
        worker.Stop();
        delete this;
        return S_OK;
    }

    ~LyricsSyncBridgeBasicPlugin() override
    {
        worker.Stop();
    }

private:
    int exportEnabled;
    LyricsSyncBridgeWorker worker;
};

class LyricsSyncBridgeDspPlugin : public IVdjPluginDsp8
{
public:
    LyricsSyncBridgeDspPlugin()
        : exportEnabled(1)
    {
    }

    HRESULT VDJ_API OnLoad() override
    {
        WriteDiagnosticFile(L"plugin-dsp-loaded.txt", "LyricsSync Bridge DSP OnLoad reached.\n");
        DeclareParameterSwitch(&exportEnabled, 0, "Export Live State", "Export", true);
        worker.Start(this, "LyricsSync Bridge dsp worker started.\n");
        return S_OK;
    }

    HRESULT VDJ_API OnGetPluginInfo(TVdjPluginInfo8* info) override
    {
        if (info == nullptr)
        {
            return E_FAIL;
        }

        info->PluginName = "LyricsSync Bridge";
        info->Author = "Kosta / Codex";
        info->Description = "Exports live VirtualDJ deck position for LyricsSync";
        info->Version = "1.0";
        info->Bitmap = nullptr;
        info->Flags = 0;
        return S_OK;
    }

    HRESULT VDJ_API OnGetUserInterface(TVdjPluginInterface8* pluginInterface) override
    {
        if (pluginInterface == nullptr)
        {
            return E_FAIL;
        }

        pluginInterface->Type = VDJINTERFACE_DEFAULT;
        return S_OK;
    }

    HRESULT VDJ_API OnStart() override
    {
        worker.Start(this, "LyricsSync Bridge dsp worker started from OnStart.\n");
        return S_OK;
    }

    HRESULT VDJ_API OnStop() override
    {
        WriteDiagnosticFile(L"plugin-dsp-stopped.txt", "LyricsSync Bridge DSP OnStop reached.\n");
        return S_OK;
    }

    HRESULT VDJ_API OnProcessSamples(float* buffer, int nb) override
    {
        return S_OK;
    }

    ULONG VDJ_API Release() override
    {
        worker.Stop();
        delete this;
        return S_OK;
    }

    ~LyricsSyncBridgeDspPlugin() override
    {
        worker.Stop();
    }

private:
    int exportEnabled;
    LyricsSyncBridgeWorker worker;
};

extern "C" VDJ_EXPORT HRESULT VDJ_API DllGetClassObject(const GUID& rclsid, const GUID& riid, void** ppObject)
{
    WriteDiagnosticFile(L"classobject-called.txt", "VirtualDJ called DllGetClassObject for LyricsSync Bridge.\n");

    if (ppObject == nullptr)
    {
        return E_FAIL;
    }

    if (memcmp(&rclsid, &CLSID_VdjPlugin8, sizeof(GUID)) == 0 &&
        memcmp(&riid, &IID_IVdjPluginBasic8, sizeof(GUID)) == 0)
    {
        *ppObject = new LyricsSyncBridgeBasicPlugin();
        WriteDiagnosticFile(L"classobject-basic-created.txt", "LyricsSync Bridge basic plugin object created.\n");
        return S_OK;
    }

    if (memcmp(&rclsid, &CLSID_VdjPlugin8, sizeof(GUID)) == 0 &&
        memcmp(&riid, &IID_IVdjPluginDsp8, sizeof(GUID)) == 0)
    {
        *ppObject = new LyricsSyncBridgeDspPlugin();
        WriteDiagnosticFile(L"classobject-dsp-created.txt", "LyricsSync Bridge dsp plugin object created.\n");
        return S_OK;
    }

    return CLASS_E_CLASSNOTAVAILABLE;
}
