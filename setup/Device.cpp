#ifndef UNICODE
#define UNICODE
#endif
#define _UNICODE
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <setupapi.h>
#include <cfgmgr32.h>
#include <newdev.h>
#include <devpropdef.h>
#include <cstdio>
#include <cwchar>

static const GUID MediaClass = {0x4d36e96c,0xe325,0x11ce,{0xbf,0xc1,0x08,0x00,0x2b,0xe1,0x03,0x18}};
static const DEVPROPKEY DriverInfPath = {{0xa8b865dd,0x2e3d,0x4094,{0xad,0x97,0xe5,0x93,0xa7,0x0c,0x75,0xd6}},5};
static constexpr wchar_t Instance[] = L"ROOT\\DROPMICAUDIO\\0000";
static constexpr wchar_t Hardware[] = L"ROOT\\DropMicAudio\0";

struct DeviceSet {
    HDEVINFO handle = SetupDiCreateDeviceInfoList(&MediaClass,nullptr);
    SP_DEVINFO_DATA data{sizeof(SP_DEVINFO_DATA)};
    ~DeviceSet() { if (handle != INVALID_HANDLE_VALUE) SetupDiDestroyDeviceInfoList(handle); }
    bool Open() { return SetupDiOpenDeviceInfoW(handle,Instance,nullptr,0,&data)!=FALSE; }
    DWORD Remove() {
        SP_REMOVEDEVICE_PARAMS args{};
        args.ClassInstallHeader.cbSize=sizeof(SP_CLASSINSTALL_HEADER);
        args.ClassInstallHeader.InstallFunction=DIF_REMOVE;
        args.Scope=DI_REMOVEDEVICE_GLOBAL;
        if (!SetupDiSetClassInstallParamsW(handle,&data,&args.ClassInstallHeader,sizeof(args)) ||
            !SetupDiCallClassInstaller(DIF_REMOVE,handle,&data)) return GetLastError();
        return ERROR_SUCCESS;
    }
};
static DWORD Install(const wchar_t* inf) {
    DeviceSet set;
    if(set.handle==INVALID_HANDLE_VALUE) return GetLastError();
    // Learn the published INF name before registering a device. Windows applies its
    // normal package trust policy at this step. Keep existing shared packages.
    wchar_t published[MAX_PATH]={}; wchar_t* filename=nullptr;
    bool newPackage=SetupCopyOEMInfW(inf,nullptr,SPOST_PATH,SP_COPY_NOOVERWRITE,published,MAX_PATH,nullptr,&filename)!=FALSE;
    if(!newPackage && GetLastError()!=ERROR_FILE_EXISTS) return GetLastError();
    bool created=false;
    DWORD error=0;
    BOOL reboot=FALSE;
    if(!set.Open()) {
        if (!SetupDiCreateDeviceInfoW(set.handle,Instance,&MediaClass,L"DropMic Audio",nullptr,0,&set.data) ||
            !SetupDiSetDeviceRegistryPropertyW(set.handle,&set.data,SPDRP_HARDWAREID,reinterpret_cast<const BYTE*>(Hardware),sizeof(Hardware)) ||
            !SetupDiCallClassInstaller(DIF_REGISTERDEVICE,set.handle,&set.data)) error=GetLastError();
        else created=true;
    }
    if(!error && !UpdateDriverForPlugAndPlayDevicesW(nullptr,Hardware,inf,INSTALLFLAG_FORCE|INSTALLFLAG_NONINTERACTIVE,&reboot))
        error=GetLastError();
    if(!error && !reboot) {
        ULONG status=0, problem=0;
        for (int i=0;i<30;i++) {
            if (CM_Get_DevNode_Status(&status,&problem,set.data.DevInst,0)==CR_SUCCESS &&
                ((status&DN_STARTED) || (status&DN_HAS_PROBLEM))) break;
            Sleep(150);
        }
        if (!(status&DN_STARTED) || (status&DN_HAS_PROBLEM)) {
            fwprintf(stderr,L"Windows device problem %lu.\n",problem);
            error=problem==52 ? ERROR_INVALID_IMAGE_HASH : ERROR_DEVICE_NOT_AVAILABLE;
        }
    }
    if(error) {
        if(created) set.Remove();
        if(newPackage && filename) SetupUninstallOEMInfW(filename,0,nullptr);
        return error;
    }
    return reboot ? ERROR_SUCCESS_REBOOT_REQUIRED : ERROR_SUCCESS;
}
static DWORD Remove() {
    DeviceSet set;
    if(set.handle==INVALID_HANDLE_VALUE) return GetLastError();
    if(!set.Open()) { DWORD e=GetLastError(); return e==ERROR_NO_SUCH_DEVINST || e==ERROR_NOT_FOUND ? ERROR_SUCCESS : e; }
    wchar_t infName[MAX_PATH]={}; DEVPROPTYPE type=0;
    const bool hasInf=SetupDiGetDevicePropertyW(set.handle,&set.data,&DriverInfPath,&type,
        reinterpret_cast<BYTE*>(infName),sizeof(infName),nullptr,0) && type==DEVPROP_TYPE_STRING;
    DWORD error=set.Remove();
    if(error) return error;
    if(hasInf && !SetupUninstallOEMInfW(infName,0,nullptr)) {
        error=GetLastError();
        if(error==ERROR_INF_IN_USE_BY_DEVICES || error==ERROR_FILE_NOT_FOUND) return ERROR_SUCCESS;
        return error;
    }
    return ERROR_SUCCESS;
}
int wmain(int argc,wchar_t** argv) {
    DWORD result=ERROR_INVALID_PARAMETER;
    if(argc==3 && wcscmp(argv[1],L"install")==0) {
        wchar_t path[MAX_PATH]; DWORD n=GetFullPathNameW(argv[2],MAX_PATH,path,nullptr);
        if(n>0 && n<MAX_PATH) result=Install(path);
    } else if(argc==2 && wcscmp(argv[1],L"remove")==0) result=Remove();
    if(result && result!=ERROR_SUCCESS_REBOOT_REQUIRED) {
        wchar_t message[512]={};
        FormatMessageW(FORMAT_MESSAGE_FROM_SYSTEM|FORMAT_MESSAGE_IGNORE_INSERTS,nullptr,result,0,message,512,nullptr);
        fwprintf(stderr,L"DropMic device setup 0x%08lx. %ls\n",result,message);
    }
    return static_cast<int>(result);
}
