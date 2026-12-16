using System;
using System.IO;

namespace Shipan {
static class Transfer {
    public static void Validate(Record r) {
        var src=Disk.Norm(r.src);var dst=Disk.Norm(r.dst);
        if(!Disk.CI.Equals(src,r.src)||!Disk.CI.Equals(dst,r.dst)||Disk.CI.Equals(Disk.Root(src),Disk.Root(dst))||
           !Disk.CI.Equals(Path.GetFileName(src),Path.GetFileName(dst))||!Disk.Types.ContainsKey(Path.GetExtension(src))||
           !Disk.Fixed(src)||!Disk.Fixed(dst)||new DriveInfo(Disk.Root(src)).DriveFormat!="NTFS"||new DriveInfo(Disk.Root(dst)).DriveFormat!="NTFS")
            throw new IOException("请选择其他 NTFS 磁盘上的文件夹");
        Disk.DirectoryGuard(Path.GetDirectoryName(src),false);
        Disk.DirectoryGuard(Path.GetDirectoryName(dst),false);
    }
    public static void Move(Record r,bool reverse) {
        string from=reverse?r.dst:r.src,to=reverse?r.src:r.dst;
        if(Disk.Exists(to))throw new IOException("目标已存在，未覆盖");
        if(String.IsNullOrEmpty(r.digest))throw new IOException("缺少内容校验值");
        string original,copy;
        using(var pin=new Pinned(from,r.size,r.stamp,reverse?null:r.fid,false)){
            original=pin.Identity;
            if(reverse && Scan.Hash(from,()=>{})!=r.digest)throw new IOException("文件已更改，未撤销");
            File.Copy(from,to,false);
            using(var next=new Pinned(to,r.size,r.stamp,null,false)){
                copy=next.Identity;
                if(Scan.Hash(to,()=>{})!=r.digest)throw new IOException("副本校验未通过，保留原件");
            }
        }
        using(new Pinned(to,r.size,r.stamp,copy,false))
        using(var old=new Pinned(from,r.size,r.stamp,original,true))old.Purge();
        if(Disk.Exists(from))throw new IOException("原件仍在，请检查两处文件");
        using(new Pinned(to,r.size,r.stamp,copy,false)){}
    }
}
}
