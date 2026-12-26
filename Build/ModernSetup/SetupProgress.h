#pragma once
#include <uiautomationclient.h>
#include <tlhelp32.h>
#include <atomic>
#include <string>
#include <vector>
#include <cwctype>

namespace SetupProgress {
struct Sample { int percent=-1; int phase=-1; std::wstring label; bool setupWindow=false; std::wstring problem; };
std::atomic<bool> stopped{false};
int percent(double value,double low,double high) {
    if(!std::isfinite(value)||!std::isfinite(low)||!std::isfinite(high)||high<=low||value<low||value>high)return -1;
    return (int)std::round((value-low)*100.0/(high-low));
}
IUIAutomation* connect() {
    IUIAutomation* client=nullptr;
    CoCreateInstance(CLSID_CUIAutomation,nullptr,CLSCTX_INPROC_SERVER,IID_IUIAutomation,(void**)&client);
    return client;
}

std::wstring lower(std::wstring value) {
    for (auto& ch : value) ch = (wchar_t)towlower(ch);
    return value;
}

int percentInText(const std::wstring& text) {
    for (size_t marker = text.find(L'%'); marker != std::wstring::npos; marker = text.find(L'%', marker + 1)) {
        size_t end = marker;
        while (end > 0 && iswspace(text[end - 1])) --end;
        size_t begin = end;
        while (begin > 0 && iswdigit(text[begin - 1])) --begin;
        if (begin == end) continue;
        int value = _wtoi(text.substr(begin, end - begin).c_str());
        if (value >= 0 && value <= 100) return value;
    }
    return -1;
}

int phaseInText(const std::wstring& source) {
    const std::wstring text = lower(source);
    const wchar_t* names[][2] = {
        {L"windows-dateien werden kopiert", L"copying windows files"},
        {L"dateien werden für die installation vorbereitet", L"getting files ready for installation"},
        {L"features werden installiert", L"installing features"},
        {L"updates werden installiert", L"installing updates"},
        {L"aktion wird abgeschlossen", L"finishing up"}
    };
    for (int phase = 0; phase < 5; ++phase) {
        for (int alias = 0; alias < 2; ++alias) {
            if (text.find(names[phase][alias]) != std::wstring::npos) return phase;
        }
    }
    return -1;
}

// Windows Setup writes its refusals and failures as ordinary text. Without this they would only be visible under "Details".
std::wstring problemInText(const std::wstring& source) {
    std::wstring result; // one line, no double spaces
    for (wchar_t ch : source) { if (iswspace(ch)) { if (!result.empty() && result.back() != L' ') result += L' '; } else result += ch; }
    while (!result.empty() && result.back() == L' ') result.pop_back();
    const std::wstring text = lower(result);
    const wchar_t* phrases[] = {
        L"kann auf diesem pc nicht", L"can't run windows 11", L"mindestanforderungen", L"minimum requirements",
        L"nicht auf diesem datenträger installiert", L"nicht auf dem ausgewählten", L"can't be installed on this",
        L"konnte nicht installiert", L"kann nicht installiert", L"konnte nicht abgeschlossen", L"kann nicht fortgesetzt", L"nicht fortsetzen",
        L"installation ist fehlgeschlagen", L"installation fehlgeschlagen", L"installation has failed", L"installation failed", L"unerwarteter fehler", L"unexpected error",
        L"antwortdatei", L"answer file", L"fehlercode", L"error code", L"0x8007", L"0xc190"
    };
    for (auto phrase : phrases) {
        if (text.find(phrase) == std::wstring::npos) continue;
        if (result.size() > 260) result = result.substr(0, 257) + L" …";
        return result;
    }
    return L"";
}

std::wstring cleanLabel(std::wstring value) {
    size_t open = value.rfind(L'(');
    if (open != std::wstring::npos && percentInText(value.substr(open)) >= 0) value.erase(open);
    while (!value.empty() && iswspace(value.back())) value.pop_back();
    return value;
}

Sample readWindow(IUIAutomation* client,HWND window,bool includeHidden=false) {
    Sample result;if(!client)return result;
    IUIAutomationElement* root=nullptr;IUIAutomationCondition* condition=nullptr;IUIAutomationElementArray* elements=nullptr;
    if(SUCCEEDED(client->ElementFromHandle(window,&root))&&root &&
       SUCCEEDED(client->CreateTrueCondition(&condition))&&condition &&
       SUCCEEDED(root->FindAll(TreeScope_Subtree,condition,&elements))&&elements){
        int count=0;elements->get_Length(&count);int bestScore=-1;std::wstring problem;
        for(int i=0;i<count;i++){
            IUIAutomationElement* element=nullptr;
            if(FAILED(elements->GetElement(i,&element))||!element)continue;
            BOOL offscreen=TRUE;element->get_CurrentIsOffscreen(&offscreen);
            if(includeHidden||!offscreen){
                BSTR name=nullptr;
                if(SUCCEEDED(element->get_CurrentName(&name))&&name){
                    std::wstring text=name;SysFreeString(name);
                    if(problem.empty())problem=problemInText(text);
                    int phase=phaseInText(text),p=percentInText(text);
                    if(phase>=0&&p>=0&&bestScore<120){
                        result={p,phase,cleanLabel(text),true};bestScore=120;
                    } else if(phase>=0&&p<0&&bestScore<90) {
                        // The final Windows Setup action often has no percentage.
                        // Its active row is still exposed as semibold/bold text.
                        IUIAutomationTextPattern* pattern=nullptr;
                        IUIAutomationTextRange* range=nullptr;
                        VARIANT weight;VariantInit(&weight);
                        bool active=false;
                        if(SUCCEEDED(element->GetCurrentPatternAs(UIA_TextPatternId,IID_IUIAutomationTextPattern,(void**)&pattern))&&pattern &&
                           SUCCEEDED(pattern->get_DocumentRange(&range))&&range && SUCCEEDED(range->GetAttributeValue(UIA_FontWeightAttributeId,&weight))){
                            if(weight.vt==VT_I4)active=weight.lVal>=600;
                            else if(weight.vt==VT_R8)active=weight.dblVal>=600.0;
                        }
                        VariantClear(&weight);if(range)range->Release();if(pattern)pattern->Release();
                        if(active){result={-1,phase,cleanLabel(text),true};bestScore=90;}
                    }
                }
                IUIAutomationRangeValuePattern* range=nullptr;
                if(bestScore<20&&SUCCEEDED(element->GetCurrentPatternAs(UIA_RangeValuePatternId,IID_IUIAutomationRangeValuePattern,(void**)&range))&&range){
                    double value=0,low=0,high=0;
                    if(SUCCEEDED(range->get_CurrentValue(&value))&&SUCCEEDED(range->get_CurrentMinimum(&low))&&SUCCEEDED(range->get_CurrentMaximum(&high))){
                        int p=percent(value,low,high);
                        if(p>=0){result.percent=p;result.phase=-1;result.setupWindow=true;bestScore=20;}
                    }
                    range->Release();
                }
            }
            element->Release();
        }
        result.problem=problem;
    }
    if(elements)elements->Release();if(condition)condition->Release();if(root)root->Release();
    return result;
}
struct Context { HWND owner;DWORD root;std::vector<DWORD> ids;std::vector<HWND> windows; };
BOOL CALLBACK collectWindow(HWND window,LPARAM parameter){
    auto& c=*(Context*)parameter;DWORD pid=0;GetWindowThreadProcessId(window,&pid);
    if(window!=c.owner&&IsWindowVisible(window)&&std::find(c.ids.begin(),c.ids.end(),pid)!=c.ids.end())c.windows.push_back(window);
    return TRUE;
}
DWORD WINAPI worker(void* parameter){
    Context c=*(Context*)parameter;delete (Context*)parameter;
    CoInitializeEx(nullptr,COINIT_MULTITHREADED);IUIAutomation* client=connect();
    while(!stopped){
        HANDLE snapshot=CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS,0);std::vector<PROCESSENTRY32W> processes;
        PROCESSENTRY32W entry={sizeof(entry)};
        if(snapshot!=INVALID_HANDLE_VALUE){if(Process32FirstW(snapshot,&entry)){do{processes.push_back(entry);}while(Process32NextW(snapshot,&entry));}CloseHandle(snapshot);}
        c.ids={c.root};
        // Only Windows Setup and its currently related descendants are inspected.
        for(int depth=0;depth<16;depth++){
            bool added=false;for(auto& p:processes){if(std::find(c.ids.begin(),c.ids.end(),p.th32ParentProcessID)!=c.ids.end()&&std::find(c.ids.begin(),c.ids.end(),p.th32ProcessID)==c.ids.end()){c.ids.push_back(p.th32ProcessID);added=true;}}
            if(!added)break;
        }
        // Some Windows Setup builds detach SetupHost from the original setup.exe
        // process tree. In WinPE these well-known executables still belong to Setup.
        for(auto& p:processes){
            if(_wcsicmp(p.szExeFile,L"setup.exe")==0||_wcsicmp(p.szExeFile,L"setuphost.exe")==0||
               _wcsicmp(p.szExeFile,L"setupprep.exe")==0){
                if(std::find(c.ids.begin(),c.ids.end(),p.th32ProcessID)==c.ids.end())c.ids.push_back(p.th32ProcessID);
            }
        }
        c.windows.clear();EnumWindows(collectWindow,(LPARAM)&c);
        Sample sample;sample.setupWindow=!c.windows.empty();
        for(HWND window:c.windows){
            auto value=readWindow(client,window);
            const std::wstring problem=sample.problem.empty()?value.problem:sample.problem;value.problem=problem;sample.problem=problem;
            if((value.percent>=0||value.phase>=0)&&(sample.percent<0||value.phase>=0)){value.setupWindow=true;sample=value;}
        }
        auto message=new Sample(sample);
        if(!PostMessageW(c.owner,WM_APP+2,0,(LPARAM)message))delete message;
        for(int i=0;i<10&&!stopped;i++)Sleep(100);
    }
    if(client)client->Release();CoUninitialize();return 0;
}
void start(HWND owner,DWORD root){
    stopped=false;auto context=new Context{owner,root,{},{}};
    HANDLE thread=CreateThread(nullptr,0,worker,context,0,nullptr);
    if(thread)CloseHandle(thread);else delete context;
}
}

