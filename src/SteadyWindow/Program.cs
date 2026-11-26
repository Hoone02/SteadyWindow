using System;
using Velopack;

namespace SteadyWindow;

public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        // 설치·업데이트·제거 때 설치기가 이 exe를 특별한 인자로 실행한다. 그 처리를 가장 먼저 해야 한다.
        VelopackApp.Build().Run();

        var app = new App();
        app.InitializeComponent();
        app.Run();
    }
}
