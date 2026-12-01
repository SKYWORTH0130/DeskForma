using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace DeskForma
{
    enum FolderTransfer { Move, Copy, Link }

    sealed class TransferResult
    {
        public readonly List<string> Moved=new List<string>();
        public readonly List<string> Failures=new List<string>();
        public int Completed;
    }

    static class FolderStorage
    {
        static readonly object transferLock=new object();
        public static string PathFor(string root,Tile tile)
        {
            Guid id;
            return Guid.TryParseExact(tile.CollectionId,"N",out id) ? Path.Combine(root,id.ToString("N")) : "";
        }

        public static Task<TransferResult> Transfer(string[] paths,string destination,FolderTransfer action)
        {
            var completion=new TaskCompletionSource<TransferResult>();
            var worker=new Thread(()=>{
                try { completion.SetResult(Perform(paths,destination,action)); }
                catch(Exception ex) { completion.SetException(ex); }
            });
            worker.SetApartmentState(ApartmentState.STA);
            worker.Start();
            return completion.Task;
        }

        static TransferResult Perform(string[] paths,string destination,FolderTransfer action)
        {
            lock(transferLock)
            {
                var result=new TransferResult();
                destination=DesktopFolders.Normalize(destination);
                if(!Directory.Exists(destination)) throw new DirectoryNotFoundException("目标目录无法访问。");
                foreach(var path in paths.Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    try
                    {
                        var source=DesktopFolders.Normalize(path);
                        var name=Path.GetFileName(source);
                        if(!Path.IsPathRooted(path) || String.IsNullOrEmpty(name))
                            throw new IOException("请选择文件或文件夹。");
                        if(String.Equals(Path.GetDirectoryName(source),destination,StringComparison.OrdinalIgnoreCase)) continue;
                        if(String.Equals(source,destination,StringComparison.OrdinalIgnoreCase) ||
                            destination.StartsWith(source.TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase))
                            throw new IOException("不能将文件夹放入自身或它的子目录。");
                        var attributes=File.GetAttributes(source);
                        if(action==FolderTransfer.Link &&
                            !String.Equals(Path.GetExtension(name),".lnk",StringComparison.OrdinalIgnoreCase))
                            CreateShortcut(source,destination,(attributes&FileAttributes.Directory)!=0);
                        else
                            ShellTransfer(source,destination,action==FolderTransfer.Move);
                        if(action==FolderTransfer.Move)
                        {
                            if(File.Exists(source) || Directory.Exists(source))
                                throw new IOException("原位置仍有此项目，请在资源管理器中核对。");
                            result.Moved.Add(source);
                        }
                        result.Completed++;
                    }
                    catch(Exception ex)
                    {
                        if(!(ex is IOException || ex is UnauthorizedAccessException ||
                            ex is ArgumentException || ex is NotSupportedException || ex is COMException ||
                            ex is System.Reflection.TargetInvocationException || ex is System.Security.SecurityException)) throw;
                        result.Failures.Add(path+" · "+ex.GetBaseException().Message);
                    }
                }
                return result;
            }
        }

        static void CreateShortcut(string source,string destination,bool directory)
        {
            var name=Path.GetFileName(source)+".lnk";
            var path=Path.Combine(destination,name);
            for(int suffix=2;File.Exists(path) || Directory.Exists(path);suffix++)
                path=Path.Combine(destination,Path.GetFileName(source)+" ("+suffix+").lnk");
            var scratch=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".lnk");
            object shell=null,link=null;
            try
            {
                shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
                link=shell.GetType().InvokeMember("CreateShortcut",System.Reflection.BindingFlags.InvokeMethod,null,shell,new object[]{scratch});
                var type=link.GetType();
                type.InvokeMember("TargetPath",System.Reflection.BindingFlags.SetProperty,null,link,new object[]{source});
                type.InvokeMember("WorkingDirectory",System.Reflection.BindingFlags.SetProperty,null,link,
                    new object[]{directory ? source : Path.GetDirectoryName(source)});
                type.InvokeMember("Save",System.Reflection.BindingFlags.InvokeMethod,null,link,new object[0]);
                File.Move(scratch,path);
            }
            finally
            {
                if(link!=null) Marshal.FinalReleaseComObject(link);
                if(shell!=null) Marshal.FinalReleaseComObject(shell);
                if(File.Exists(scratch)) File.Delete(scratch);
            }
        }

        static readonly Guid FileOperationClass=new Guid("3ad05575-8857-4850-9277-11b85bdb8e09");
        static readonly Guid ShellItemInterface=new Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe");

        static void ShellTransfer(string source,string destination,bool move)
        {
            IFileOperation operation=null;
            IShellItem item=null,folder=null;
            try
            {
                var iid=ShellItemInterface;
                Marshal.ThrowExceptionForHR(SHCreateItemFromParsingName(source,IntPtr.Zero,ref iid,out item));
                Marshal.ThrowExceptionForHR(SHCreateItemFromParsingName(destination,IntPtr.Zero,ref iid,out folder));
                operation=(IFileOperation)Activator.CreateInstance(Type.GetTypeFromCLSID(FileOperationClass,true));
                const uint silent=0x0004, renameOnCollision=0x0008, noErrorUI=0x0400,
                    noConnectedElements=0x2000, earlyFailure=0x00100000, preserveExtensions=0x00200000, addUndoRecord=0x20000000;
                operation.SetOperationFlags(silent|renameOnCollision|noErrorUI|noConnectedElements|earlyFailure|preserveExtensions|addUndoRecord);
                if(move) operation.MoveItem(item,folder,null,IntPtr.Zero);
                else operation.CopyItem(item,folder,null,IntPtr.Zero);
                int outcome=operation.PerformOperations();
                bool aborted=operation.GetAnyOperationsAborted();
                Marshal.ThrowExceptionForHR(outcome);
                if(aborted) throw new IOException("Windows 未能完成此文件操作。");
            }
            finally
            {
                if(operation!=null) Marshal.FinalReleaseComObject(operation);
                if(folder!=null) Marshal.ReleaseComObject(folder);
                if(item!=null) Marshal.ReleaseComObject(item);
            }
        }

        [DllImport("shell32.dll",CharSet=CharSet.Unicode)]
        static extern int SHCreateItemFromParsingName(string path,IntPtr bind,ref Guid iid,
            out IShellItem item);

        [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItem {}

        // All slots of the native IFileOperation vtable are declared in Windows SDK order.
        [ComImport, Guid("947aab5f-0a5c-4c13-b4d6-4bf7836fc9f8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFileOperation
        {
            uint Advise(IntPtr progressSink);
            void Unadvise(uint cookie);
            void SetOperationFlags(uint flags);
            void SetProgressMessage([MarshalAs(UnmanagedType.LPWStr)] string message);
            void SetProgressDialog(IntPtr dialog);
            void SetProperties(IntPtr properties);
            void SetOwnerWindow(IntPtr owner);
            void ApplyPropertiesToItem(IntPtr item);
            void ApplyPropertiesToItems(IntPtr items);
            void RenameItem(IntPtr item,[MarshalAs(UnmanagedType.LPWStr)] string name,IntPtr sink);
            void RenameItems(IntPtr items,[MarshalAs(UnmanagedType.LPWStr)] string name);
            void MoveItem(IShellItem item,IShellItem folder,
                [MarshalAs(UnmanagedType.LPWStr)] string name,IntPtr sink);
            void MoveItems(IntPtr items,IntPtr folder);
            void CopyItem(IShellItem item,IShellItem folder,
                [MarshalAs(UnmanagedType.LPWStr)] string name,IntPtr sink);
            void CopyItems(IntPtr items,IntPtr folder);
            void DeleteItem(IntPtr item,IntPtr sink);
            void DeleteItems(IntPtr items);
            void NewItem(IntPtr folder,uint attributes,[MarshalAs(UnmanagedType.LPWStr)] string name,
                [MarshalAs(UnmanagedType.LPWStr)] string template,IntPtr sink);
            [PreserveSig] int PerformOperations();
            [return: MarshalAs(UnmanagedType.Bool)] bool GetAnyOperationsAborted();
        }
    }
}
