/* Stand-in NVIDIA and AMD driver libraries for build machines without a GPU.
   They export the vendor entry points with the vendor calling conventions and
   structure layouts, so the real P/Invoke path runs. They prove nothing about a
   real driver or sensor. Never copy them onto a computer with a real GPU driver. */
#include <windows.h>
#include <string.h>
#define API __declspec(dllexport) int __cdecl
#ifdef FAKE_NVML
static int opened;
API nvmlInit_v2(void){opened++;return 0;}
API nvmlShutdown(void){opened--;return 0;}
API nvmlDeviceGetCount_v2(unsigned *count){if(!opened)return 1;*count=2;return 0;}
API nvmlDeviceGetHandleByIndex_v2(unsigned index,void **device){if(!opened||index>1)return 2;*device=(void*)(ULONG_PTR)(0x100000000ULL+index);return 0;}
API nvmlDeviceGetPciInfo_v3(void *device,unsigned char *pci){unsigned index=(unsigned)((ULONG_PTR)device-0x100000000ULL),bus=index?0xB3:0x17;if(index>1)return 2;memset(pci,0xCC,68);memcpy(pci+20,&bus,4);memset(pci+24,0,4);return 0;}
API nvmlDeviceGetTemperature(void *device,int sensor,unsigned *celsius){unsigned index=(unsigned)((ULONG_PTR)device-0x100000000ULL);if(index>1||sensor!=0)return 2;*celsius=index?71:43;return 0;}
#else
typedef void *(__stdcall *Allocate)(int);
static int context;
/* Three cards behind the three Overdrive generations; the first has two outputs. */
static const int bus[4]={3,3,7,9},version[4]={8,8,7,5};
API ADL2_Main_Control_Create(Allocate allocate,int connected,void **out){void *p=allocate(64);if(!p||connected!=1)return -1;memset(p,0,64);*out=&context;return 0;}
API ADL2_Main_Control_Destroy(void *c){return c==&context?0:-1;}
API ADL2_Adapter_NumberOfAdapters_Get(void *c,int *count){if(c!=&context)return -1;*count=4;return 0;}
API ADL2_Adapter_AdapterInfo_Get(void *c,unsigned char *info,int size){int i,index;if(c!=&context||size!=4*1572)return -1;for(i=0;i<4;i++){index=i+10;memcpy(info+i*1572+4,&index,4);memcpy(info+i*1572+264,&bus[i],4);}return 0;}
API ADL2_Overdrive_Caps(void *c,int adapter,int *supported,int *enabled,int *v){if(c!=&context)return -1;*supported=*enabled=1;*v=version[adapter-10];return 0;}
API ADL2_New_QueryPMLogData_Get(void *c,int adapter,int *data){if(c!=&context||version[adapter-10]!=8)return -1;memset(data,0,2052);data[1+8*2]=1;data[2+8*2]=52;data[1+27*2]=1;data[2+27*2]=88;return 0;}
API ADL2_OverdriveN_Temperature_Get(void *c,int adapter,int type,int *value){if(c!=&context||type!=1||version[adapter-10]!=7)return -1;*value=61000;return 0;}
API ADL2_Overdrive5_Temperature_Get(void *c,int adapter,int controller,int *value){if(c!=&context||controller!=0||value[0]!=8||version[adapter-10]!=5)return -1;value[1]=67500;return 0;}
#endif
