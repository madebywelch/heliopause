using UnityEngine;

namespace Heliopause
{
    public sealed partial class HeldTools
    {
        // The tool without its front, as it stands while somebody changes that.
        internal (Mesh mesh,Material[] finish) OpenShell(bool finned)
        {
            var cast=new Casting();
            cast.ShellBody(finned);
            cast.Seams(Casting.Seam);
            var mesh=cast.Finish("Open shell",Claw.Finishes,out var used);
            return (mesh,used);
        }
    }
}
