using System;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace AutoguiderAssistant {

    /// <summary>
    /// Windows helpers: who started a process, who is listening on a port.
    /// </summary>
    internal static class ProcessTools {

        // ---- Which process is listening on this IPv4 address and port? -------------------------------------
        // Windows keeps that list (the same one "netstat -ano" shows). Returns 0 if no process is listening there.

        [StructLayout(LayoutKind.Sequential)]
        private struct TcpRowOwnerPid {
            public uint State;
            public uint LocalAddress;
            public uint LocalPort;
            public uint RemoteAddress;
            public uint RemotePort;
            public uint OwningProcessId;
        }

        [DllImport("iphlpapi.dll", SetLastError = true)]
        private static extern uint GetExtendedTcpTable(
            IntPtr tcpTable, ref int size, bool sort, int addressFamily, int tableClass, uint reserved);

        internal static int GetListeningProcessId(IPAddress address, int port) {
            const int AfInet = 2;
            const int TcpTableOwnerPidListener = 3;
            const uint ErrorInsufficientBuffer = 122;

            try {
                if (address.AddressFamily != AddressFamily.InterNetwork) {
                    return 0;
                }

                int size = 0;
                GetExtendedTcpTable(IntPtr.Zero, ref size, false, AfInet, TcpTableOwnerPidListener, 0);

                for (int attempt = 0; attempt < 5; attempt++) {
                    size += 1024;
                    IntPtr buffer = Marshal.AllocHGlobal(size);
                    try {
                        uint result = GetExtendedTcpTable(buffer, ref size, false, AfInet, TcpTableOwnerPidListener, 0);
                        if (result == 0) {
                            return FindListener(buffer, address, port);
                        }
                        if (result != ErrorInsufficientBuffer) {
                            return 0;
                        }
                    } finally {
                        Marshal.FreeHGlobal(buffer);
                    }
                }
            } catch (Exception ex) {
                NINA.Core.Utility.Logger.Warning("Autoguider Assistant: could not read the list of listening ports: " + ex.Message);
            }
            return 0;
        }

        private static int FindListener(IntPtr table, IPAddress address, int port) {
            uint wanted = BitConverter.ToUInt32(address.GetAddressBytes(), 0);
            int rows = Marshal.ReadInt32(table);
            int rowSize = Marshal.SizeOf(typeof(TcpRowOwnerPid));
            IntPtr rowPointer = IntPtr.Add(table, 4);
            for (int i = 0; i < rows; i++) {
                var row = (TcpRowOwnerPid)Marshal.PtrToStructure(rowPointer, typeof(TcpRowOwnerPid));
                // The port is stored in network byte order in the low 16 bits
                int rowPort = (int)(((row.LocalPort & 0xFF) << 8) | ((row.LocalPort >> 8) & 0xFF));
                // Listening on this address, or on all addresses (0.0.0.0)
                if (rowPort == port && (row.LocalAddress == wanted || row.LocalAddress == 0)) {
                    return (int)row.OwningProcessId;
                }
                rowPointer = IntPtr.Add(rowPointer, rowSize);
            }
            return 0;
        }

        // ---- Who started this process? ---------------------------------------------------------------------

        [StructLayout(LayoutKind.Sequential)]
        private struct ProcessBasicInformation {
            public IntPtr ExitStatus;
            public IntPtr PebBaseAddress;
            public IntPtr AffinityMask;
            public IntPtr BasePriority;
            public IntPtr UniqueProcessId;
            public IntPtr InheritedFromUniqueProcessId;
        }

        [DllImport("ntdll.dll")]
        private static extern int NtQueryInformationProcess(
            IntPtr processHandle, int processInformationClass, ref ProcessBasicInformation processInformation,
            int processInformationLength, out int returnLength);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint desiredAccess, bool inheritHandle, int processId);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr handle);

        /// <summary>The process id of the process that started the given process. Throws if it can not be read.</summary>
        internal static int GetParentProcessId(int processId) {
            const uint ProcessQueryLimitedInformation = 0x1000;
            IntPtr handle = OpenProcess(ProcessQueryLimitedInformation, false, processId);
            if (handle == IntPtr.Zero) {
                throw new InvalidOperationException("could not open process " + processId);
            }
            try {
                var information = new ProcessBasicInformation();
                int status = NtQueryInformationProcess(handle, 0, ref information, Marshal.SizeOf(typeof(ProcessBasicInformation)), out int returned);
                if (status != 0) {
                    throw new InvalidOperationException("could not read the parent of process " + processId + " (status " + status + ")");
                }
                return (int)information.InheritedFromUniqueProcessId.ToInt64();
            } finally {
                CloseHandle(handle);
            }
        }

        // ---- Closing ---------------------------------------------------------------------------------------

        /// <summary>
        /// Asks the program's main window to close, like clicking the X. Never a kill.
        /// The process object is disposed.
        /// </summary>
        internal static void AskToClose(Process process, string programName) {
            try {
                if (HasExited(process)) {
                    NINA.Core.Utility.Logger.Info("Autoguider Assistant: " + programName + " (process " + process.Id + ") has already closed.");
                    return;
                }
                if (process.CloseMainWindow()) {
                    NINA.Core.Utility.Logger.Info("Autoguider Assistant: asked " + programName + " (process " + process.Id + ") to close.");
                } else {
                    NINA.Core.Utility.Logger.Warning("Autoguider Assistant: " + programName + " (process " + process.Id + ") has no window that could be asked to close.");
                }
            } catch (Exception ex) {
                NINA.Core.Utility.Logger.Warning("Autoguider Assistant: could not close " + programName + ": " + ex.Message);
            } finally {
                process.Dispose();
            }
        }

        private static bool HasExited(Process process) {
            try {
                return process.HasExited;
            } catch (Exception) {
                return true;
            }
        }
    }
}
