using System;
using System.IO;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Windows.Forms;

internal static class ReleaseGuard
{
    // The approved binary is unchanged. Only the main application enforces this pin.
    internal const string ApprovedHelper="F5CFC563D02D7BCD28A3AEFF0015D93E1FC80D3C6CF68F4BA23E4ECE81FCA346";
    internal static FileStream OpenHelper(string root)
    {
        string folder=Path.Combine(root,"vk");
        string file=Path.Combine(folder,"dfy_hid.exe");
        if(!File.Exists(file)) throw new FileNotFoundException("缺少 vk\\dfy_hid.exe，请使用完整发行包。");
        if(((File.GetAttributes(root)|File.GetAttributes(folder)|File.GetAttributes(file)) & FileAttributes.ReparsePoint)!=0)
            throw new InvalidDataException("运行目录或组件含重定向链接，请使用原始目录。");
        var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read);
        try
        {
            using(var sha=SHA256.Create())
            {
                string hash=BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","");
                if(hash!=ApprovedHelper) throw new InvalidDataException("虚拟键盘组件校验失败，已阻止启动。请恢复原版组件。");
            }
            return stream;
        }
        catch { stream.Dispose(); throw; }
    }

    internal static bool ProtectedRuntime(string file)
    {
        try
        {
            string root=Path.GetDirectoryName(file);
            string vk=Path.Combine(root,"vk");
            foreach(string path in new[]{root,file,vk,Path.Combine(vk,"dfy_hid.exe")})
            {
                if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0) return false;
                FileSystemSecurity acl=Directory.Exists(path) ? (FileSystemSecurity)Directory.GetAccessControl(path) : File.GetAccessControl(path);
                if(!Trusted((SecurityIdentifier)acl.GetOwner(typeof(SecurityIdentifier)))) return false;
                foreach(FileSystemAccessRule rule in acl.GetAccessRules(true,true,typeof(SecurityIdentifier)))
                {
                    if(rule.AccessControlType!=AccessControlType.Allow ||
                        (rule.PropagationFlags&PropagationFlags.InheritOnly)!=0) continue;
                    const FileSystemRights unsafeRights=FileSystemRights.Write|FileSystemRights.Delete|
                        FileSystemRights.ChangePermissions|FileSystemRights.TakeOwnership|FileSystemRights.DeleteSubdirectoriesAndFiles;
                    if((rule.FileSystemRights&unsafeRights)!=0 && !Trusted((SecurityIdentifier)rule.IdentityReference)) return false;
                }
            }
            return true;
        }
        catch { return false; }
    }

    static bool Trusted(SecurityIdentifier id)
    {
        return id!=null && (id.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid) ||
            id.IsWellKnown(WellKnownSidType.LocalSystemSid) ||
            id.Value=="S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464");
    }

    internal static bool HasConsent(string settings)
    {
        string marker=Path.Combine(settings,"keyboard-consent-v1.txt");
        return File.Exists(marker) && new FileInfo(marker).Length<256 &&
            File.ReadAllText(marker)==ApprovedHelper;
    }

    internal static bool Consent(string settings)
    {
        if(HasConsent(settings)) return true;
        string marker=Path.Combine(settings,"keyboard-consent-v1.txt");
        if(MessageBox.Show("轻连按键需要管理员权限。进入目标窗口时，HIDMaestro 可能安装系统驱动、创建虚拟键盘和鼠标。应用通过 Raw Input 获取键盘事件，检查鼠标、输入焦点和剑三进程的专用显存。\n\n默认仅在剑三前台连按。F8 暂停，F9 切换方案。输入密码前请手动暂停。开机启动需在设置中单独开启。\n\n是否允许启用此版本？允许后会记住本次选择，助手升级后需重新授权。选择“否”将退出，不会启动助手。",
            "轻连按键 · 首次使用",MessageBoxButtons.YesNo,MessageBoxIcon.Information,
            MessageBoxDefaultButton.Button2)!=DialogResult.Yes) return false;
        Directory.CreateDirectory(settings);
        string temp=marker+"."+Guid.NewGuid().ToString("N");
        using(var writer=new StreamWriter(new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)))
            writer.Write(ApprovedHelper);
        if(File.Exists(marker)) File.Replace(temp,marker,null);
        else File.Move(temp,marker);
        return true;
    }
}
