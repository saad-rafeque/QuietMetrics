using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace QuietMetrics {
// The processor's own description, without any driver.
internal sealed class CpuModel {
    internal string Vendor="",Name="";internal int Family;
    internal bool Intel {get{return Vendor=="GenuineIntel";}}
    // Zen 1 (17h) to Zen 5 (1Ah). Older AMD processors use other registers.
    internal bool Zen {get{return Vendor=="AuthenticAMD"&&(Family==0x17||Family==0x19||Family==0x1A);}}
    internal bool Supported {get{return Environment.Is64BitOperatingSystem&&(Intel||Zen);}}
    internal static CpuModel Read(){
        using(var key=Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0"))
            return key==null?new CpuModel():Describe(Convert.ToString(key.GetValue("VendorIdentifier")),Convert.ToString(key.GetValue("Identifier")),Convert.ToString(key.GetValue("ProcessorNameString")));
    }
    internal static CpuModel Describe(string vendor,string identifier,string name){
        var family=Regex.Match(identifier??"",@"Family (\d+)",RegexOptions.CultureInvariant);
        return new CpuModel{Vendor=(vendor??"").Trim(),Name=(name??"").Trim(),Family=family.Success?int.Parse(family.Groups[1].Value,CultureInfo.InvariantCulture):0};
    }
}

// Register formats. Intel: Software Developer's Manual, MSRs 19Ch, 1A2h and 1B1h.
// AMD: register 59800h as read by the Linux k10temp driver.
internal static class CpuRegisters {
    internal const uint CoreStatus=0x19C,Target=0x1A2,PackageStatus=0x1B1,AmdTemperature=0x59800;
    internal static double Intel(ulong target,ulong status){
        double maximum=(target>>16)&0xFF;if(maximum<60||maximum>125)return double.NaN;
        return ReadingValidity.Celsius(maximum-((status>>16)&0x7F));
    }
    internal static bool CoreValid(ulong status){return (status&0x80000000)!=0;}
    internal static double Amd(uint value,string model){
        if(value==0||value==uint.MaxValue)return double.NaN;
        double celsius=(value>>21)*.125;if((value&0x80000)!=0||(value&0x30000)==0x30000)celsius-=49;
        return ReadingValidity.Celsius(celsius-Offset(model));
    }
    // These models report a control value above the real temperature.
    static double Offset(string model){
        if(GpuVendor.Has(model,"Ryzen 5 1600X")||GpuVendor.Has(model,"Ryzen 7 1700X")||GpuVendor.Has(model,"Ryzen 7 1800X"))return 20;
        if(GpuVendor.Has(model,"Ryzen 7 2700X"))return 10;
        return GpuVendor.Has(model,"Ryzen Threadripper 19")||GpuVendor.Has(model,"Ryzen Threadripper 29")?27:0;
    }
}

// The installed PawnIO driver with one of its author's signed, read-limited modules.
internal sealed class PawnDevice : IDisposable {
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern SafeFileHandle CreateFile(string name,uint access,uint share,IntPtr security,uint mode,uint flags,IntPtr template);
    [DllImport("kernel32.dll",SetLastError=true)] static extern bool DeviceIoControl(SafeFileHandle device,uint code,byte[] input,int inputSize,byte[] output,int outputSize,out int returned,IntPtr overlapped);
    const uint Load=0xA1B22084,Execute=0xA1B22104;
    readonly SafeFileHandle device;
    internal PawnDevice(string module){
        device=CreateFile(@"\\?\GLOBALROOT\Device\PawnIO",3,3,IntPtr.Zero,3,0x80,IntPtr.Zero);
        if(device.IsInvalid){int error=Marshal.GetLastWin32Error();device.Dispose();throw new Win32Exception(error);}
        byte[] code;using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream(module))using(var copy=new MemoryStream()){stream.CopyTo(copy);code=copy.ToArray();}
        int returned;if(!DeviceIoControl(device,Load,code,code.Length,null,0,out returned,IntPtr.Zero)){int error=Marshal.GetLastWin32Error();device.Dispose();throw new NotSupportedException("The driver module did not load (error "+error+").");}
    }
    // Null when the processor or driver refuses the register.
    internal ulong? Read(string function,uint register,out int error){
        var input=new byte[40];Encoding.ASCII.GetBytes(function,0,function.Length,input,0);BitConverter.GetBytes((ulong)register).CopyTo(input,32);
        var output=new byte[8];int returned;bool ok=DeviceIoControl(device,Execute,input,input.Length,output,output.Length,out returned,IntPtr.Zero);error=ok?0:Marshal.GetLastWin32Error();
        return ok&&returned==8?BitConverter.ToUInt64(output,0):(ulong?)null;
    }
    public void Dispose(){device.Dispose();}
}

internal sealed class CpuReader : IDisposable {
    [DllImport("kernel32.dll")] static extern IntPtr GetCurrentThread();
    [DllImport("kernel32.dll")] static extern UIntPtr SetThreadAffinityMask(IntPtr thread,UIntPtr mask);
    [DllImport("kernel32.dll")] static extern bool GetLogicalProcessorInformation(byte[] buffer,ref int size);
    readonly CpuModel cpu;readonly PawnDevice device;readonly ulong[] packages;Mutex bus;
    internal CpuReader(CpuModel model){cpu=model;packages=cpu.Intel?Packages():null;device=new PawnDevice(cpu.Intel?"QuietMetrics.IntelMSR":"QuietMetrics.AMDFamily17");}
    internal CpuSample Read(){return cpu.Intel?ReadIntel():ReadAmd();}
    static CpuSample Result(double celsius,string detail){return new CpuSample{State=double.IsNaN(celsius)?CpuState.Failed:CpuState.Reading,Celsius=celsius,Detail=detail};}
    // The registers answer for the processor that asks, so ask on each one.
    CpuSample ReadIntel(){
        double hottest=double.NaN;string detail="CPU package",problem="No processor answered.";
        Thread.BeginThreadAffinity();
        try{
            foreach(ulong package in packages){
                UIntPtr before=Pin(package&(~package+1));if(before==UIntPtr.Zero)continue;
                try{
                    int error;var target=device.Read("ioctl_read_msr",CpuRegisters.Target,out error);if(target==null){problem="Register 1A2h: error "+error;continue;}
                    var status=device.Read("ioctl_read_msr",CpuRegisters.PackageStatus,out error);double celsius=double.NaN;
                    if(status!=null)celsius=CpuRegisters.Intel(target.Value,status.Value);
                    else{detail="hottest core";for(int i=0;i<64;i++)if((package>>i&1)!=0&&Pin(1UL<<i)!=UIntPtr.Zero){var core=device.Read("ioctl_read_msr",CpuRegisters.CoreStatus,out error);if(core!=null&&CpuRegisters.CoreValid(core.Value))celsius=Hotter(celsius,CpuRegisters.Intel(target.Value,core.Value));}}
                    if(double.IsNaN(celsius))problem="Registers 1A2h="+target.Value.ToString("X")+" 1B1h="+(status==null?"error "+error:status.Value.ToString("X"));
                    hottest=Hotter(hottest,celsius);
                }finally{SetThreadAffinityMask(GetCurrentThread(),before);}
            }
        }finally{Thread.EndThreadAffinity();}
        return Result(hottest,double.IsNaN(hottest)?problem:detail);
    }
    static double Hotter(double a,double b){return double.IsNaN(a)||b>a?b:a;}
    static UIntPtr Pin(ulong mask){return SetThreadAffinityMask(GetCurrentThread(),new UIntPtr(mask));}
    static ulong[] Packages(){
        int size=0;GetLogicalProcessorInformation(null,ref size);var data=new byte[Math.Max(32,size)];size=data.Length;
        var found=new List<ulong>();if(GetLogicalProcessorInformation(data,ref size))for(int at=0;at+32<=size;at+=32)if(BitConverter.ToInt32(data,at+8)==3)found.Add(BitConverter.ToUInt64(data,at));
        return found.Count==0?new[]{1UL}:found.ToArray();
    }
    // The register is reached through a shared index, so every monitor takes turns.
    CpuSample ReadAmd(){
        if(bus==null){bool created;var everyone=new MutexSecurity();everyone.AddAccessRule(new MutexAccessRule(new SecurityIdentifier(WellKnownSidType.WorldSid,null),MutexRights.FullControl,AccessControlType.Allow));bus=new Mutex(false,@"Global\Access_PCI",out created,everyone);}
        bool held=false;ulong? value;int error;
        try{
            try{held=bus.WaitOne(1000);}catch(AbandonedMutexException){held=true;}
            if(!held)return Result(double.NaN,"Another program is holding the sensor.");
            value=device.Read("ioctl_read_smn",CpuRegisters.AmdTemperature,out error);
        }finally{if(held)bus.ReleaseMutex();}
        double celsius=value==null?double.NaN:CpuRegisters.Amd((uint)value.Value,cpu.Name);
        return Result(celsius,double.IsNaN(celsius)?"Register 59800h: "+(value==null?"error "+error:value.Value.ToString("X")):"Tctl/Tdie");
    }
    public void Dispose(){device.Dispose();if(bus!=null)bus.Dispose();}
}

// Runs as a Windows service, because only administrators and services may use the
// driver. It reads one temperature every two seconds and does nothing else.
internal sealed class CpuService : ServiceBase {
    internal const string Id="QuietMetricsCpu";
    readonly ManualResetEvent stop=new ManualResetEvent(false);Thread worker;
    CpuService(){ServiceName=Id;CanShutdown=true;}
    internal static int Start(){Run(new CpuService());return 0;}
    protected override void OnStart(string[] args){worker=new Thread(Work){IsBackground=true,Name="CPU temperature"};worker.Start();}
    protected override void OnStop(){stop.Set();if(worker!=null)worker.Join(5000);}
    protected override void OnShutdown(){OnStop();}
    void Work(){
        CpuReader reader=null;long retry=0;int failures=0;var cpu=CpuModel.Read();
        // A reader can hold the previous block for a moment after a restart.
        MemoryMappedFile block=null;for(int i=0;block==null;i++)try{block=CpuBoard.Create(CpuBoard.Shared);}catch(IOException){if(i==20)throw;Thread.Sleep(200);}
        using(var board=block)try{
            var sample=new CpuSample{State=CpuState.Failed};
            do{
                try{
                    if(!cpu.Supported)sample=new CpuSample{State=CpuState.Unsupported,Detail="Not a supported processor."};
                    else if(reader!=null||Native.Now>=retry){
                        if(reader==null){retry=Native.Now+15000;reader=new CpuReader(cpu);}
                        sample=reader.Read();
                        // The driver may have been updated or restarted.
                        if(sample.State==CpuState.Reading)failures=0;else if(++failures%10==0){reader.Dispose();reader=null;}
                    }
                }
                catch(Win32Exception ex){sample=new CpuSample{State=CpuState.NoDriver,Detail="PawnIO driver: error "+ex.NativeErrorCode};}
                catch(NotSupportedException ex){sample=new CpuSample{State=CpuState.Unsupported,Detail=ex.Message};}
                catch(Exception ex){sample=new CpuSample{State=CpuState.Failed,Detail=ex.GetType().Name};}
                CpuBoard.Write(board,sample,Native.Now);
            }while(!stop.WaitOne(2000));
        }finally{if(reader!=null)reader.Dispose();}
    }
}

// Runs once with administrator rights, after the user agreed in the app and in
// the Windows prompt.
internal static class CpuSetup {
    internal const int Ready=0,Failed=1,Unsupported=3,Restart=10,NoReading=11;
    const string Driver="https://github.com/namazso/PawnIO.Setup/releases/download/2.2.0/PawnIO_setup.exe",DriverHash="1f519a22e47187f70a1379a48ca604981c4fcf694f4e65b734aaa74a9fba3032";
    // Only administrators can change files here, so a service may run from it.
    static string Folder {get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"QuietMetrics");}}
    static string Program {get{return Path.Combine(Folder,"QuietMetricsCpu.exe");}}
    internal static bool Installed {get{using(var key=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\"+CpuService.Id))return key!=null;}}
    static string DriverVersion {get{
        foreach(var view in new[]{RegistryView.Registry64,RegistryView.Registry32})using(var root=RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,view))using(var key=root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO"))if(key!=null)return Convert.ToString(key.GetValue("DisplayVersion"));
        return null;
    }}
    internal static int Install(){
        try{
            if(!CpuModel.Read().Supported)return Unsupported;
            Delete();Directory.CreateDirectory(Folder);bool added=false,restart=false;Version version;
            if(!Version.TryParse(DriverVersion??"",out version)||version.Major<2){
                string setup=Path.Combine(Folder,"PawnIO_setup.exe");
                try{
                    byte[] file=Updater.Download(Driver);if(Updater.Hash(file)!=DriverHash)throw new InvalidDataException("The PawnIO download does not match its known checksum, so it was not installed.");
                    File.WriteAllBytes(setup,file);int code=Execute(setup,"-install -silent",120000);Note("PawnIO 2.2.0 setup returned "+code);
                    // 183: already registered. 3010: Windows must restart first.
                    if(code!=0&&code!=183&&code!=3010)throw new InvalidOperationException("The PawnIO setup failed with code "+code+".");
                    added=code==0;restart=code==3010;
                    var result=Register();if(restart)return Restart;
                    if(result.State==CpuState.Reading){Note("CPU temperature works: "+result.Detail);return Ready;}
                    // Leave nothing behind that does not help this computer.
                    Note("No CPU temperature: "+result.State+", "+result.Detail);Delete();if(added)Note("PawnIO removal returned "+Execute(setup,"-uninstall -silent",120000));return NoReading;
                }finally{File.Delete(setup);if(Directory.Exists(Folder)&&!Directory.EnumerateFileSystemEntries(Folder).Any())Directory.Delete(Folder);}
            }
            var reading=Register();if(reading.State==CpuState.Reading)return Ready;
            Note("No CPU temperature with PawnIO "+version+": "+reading.State+", "+reading.Detail);Delete();return NoReading;
        }catch(Exception ex){Config.Log(ex);try{Delete();}catch(Exception again){Config.Log(again);}return Failed;}
    }
    internal static int Remove(){try{Delete();return Ready;}catch(Exception ex){Config.Log(ex);return Failed;}}
    static void Note(string text){Config.Log(new InvalidOperationException(text));}
    static CpuSample Register(){
        File.Copy(System.Windows.Forms.Application.ExecutablePath,Program,true);
        Control("create "+CpuService.Id+" binPath= \"\\\""+Program+"\\\" --cpu-service\" start= auto DisplayName= \"QuietMetrics CPU temperature\"");
        Control("description "+CpuService.Id+" \"Reads the CPU temperature for QuietMetrics. Turn it off in QuietMetrics under Settings, Behavior.\"");
        Control("start "+CpuService.Id);
        var clock=Stopwatch.StartNew();var sample=new CpuSample();
        while(clock.ElapsedMilliseconds<20000){Thread.Sleep(500);var next=CpuBoard.Read(CpuBoard.Shared,Native.Now);if(next.State!=CpuState.Off)sample=next;if(sample.State==CpuState.Reading||sample.State==CpuState.Unsupported)break;if(sample.State==CpuState.Failed&&clock.ElapsedMilliseconds>8000)break;}
        return sample;
    }
    static void Delete(){
        if(Installed){
            using(var service=new ServiceController(CpuService.Id)){if(service.Status!=ServiceControllerStatus.Stopped){try{service.Stop();}catch(InvalidOperationException){}service.WaitForStatus(ServiceControllerStatus.Stopped,TimeSpan.FromSeconds(15));}}
            Control("delete "+CpuService.Id);
        }
        // Windows releases the file shortly after the service has stopped.
        for(int i=0;File.Exists(Program);i++)try{File.Delete(Program);}catch(UnauthorizedAccessException){if(i==20)throw;Thread.Sleep(250);}catch(IOException){if(i==20)throw;Thread.Sleep(250);}
        if(Directory.Exists(Folder)&&!Directory.EnumerateFileSystemEntries(Folder).Any())Directory.Delete(Folder);
    }
    static void Control(string arguments){int code=Execute(Path.Combine(Environment.SystemDirectory,"sc.exe"),arguments,30000);if(code!=0)throw new InvalidOperationException("Service setup failed with code "+code+": "+arguments.Split(' ')[0]);}
    static int Execute(string file,string arguments,int wait){
        using(var process=Process.Start(new ProcessStartInfo(file,arguments){UseShellExecute=false,CreateNoWindow=true})){if(!process.WaitForExit(wait))throw new System.TimeoutException(Path.GetFileName(file)+" did not finish.");return process.ExitCode;}
    }
    // Asks Windows for administrator rights and returns the result of the step.
    internal static int Elevate(bool install){
        using(var process=Process.Start(new ProcessStartInfo(System.Windows.Forms.Application.ExecutablePath,install?"--cpu-setup":"--cpu-remove"){UseShellExecute=true,Verb="runas"})){process.WaitForExit();return process.ExitCode;}
    }
}
}
