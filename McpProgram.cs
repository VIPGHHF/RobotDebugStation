using System;

namespace RobotDebugStation
{
    internal static class McpProgram
    {
        [STAThread]
        private static void Main(string[] args)
        {
            SessionStore.EnsureFolders();
            new McpServer().RunStdio();
        }
    }
}
