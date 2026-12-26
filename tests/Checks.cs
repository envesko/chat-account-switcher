using System;
using System.IO;
using System.Windows.Forms;
internal static class Checks {
    [STAThread] static int Main(){
        try{
            Application.EnableVisualStyles();
            var root=Path.GetFullPath("artifacts");
            CatalogTests.Run(root);
            IntegrationTests.Run(root);
            LauncherTests.Run();
            RecoveryTests.Run();
            DispatchTests.Run();
            if(Test.Run()!=0)return 1;
            HealthTests.Run();
            ManagerTests.Run(root);
            return 0;
        }catch(Exception ex){Console.WriteLine(ex.ToString());return 1;}
    }
}
