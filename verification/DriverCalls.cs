using System;
using System.Linq;
namespace QuietMetrics {
// Runs the shipping driver calls against verification/FakeDrivers.c.
internal static class DriverCalls {
    static int failures;
    static void Expect(string name,VendorLibrary library,string expected){
        using(library)for(int pass=0;pass<3;pass++){
            // The second pass reuses the open library; the third reopens it.
            string actual=string.Join(" ",library.Read().Select(x=>x.Bus+":"+x.Device+"="+x.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            if(actual!=expected){failures++;Console.WriteLine("FAIL: "+name+" expected '"+expected+"' but read '"+actual+"'");return;}
            if(pass==1)library.Dispose();
        }
        Console.WriteLine("PASS: "+name+" calls against a stand-in driver: "+expected);
    }
    static int Main(){
        Expect("NVIDIA",new NvidiaLibrary(),"23:0=43 179:0=71");
        Expect("AMD",new AmdLibrary(),"3:0=52 7:0=61 9:0=67.5");
        return failures;
    }
}
}
