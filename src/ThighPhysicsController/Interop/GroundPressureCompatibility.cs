#if SOMA_KK
using System.Runtime.CompilerServices;
using UnityEngine;

namespace ThighPhysicsController;

// KK_SomaGroundPressure 1.0.1 patches this signature during Start and aborts
// if it is missing. That plugin owns its own onPostRender callback. Soma
// deliberately never subscribes this method to a camera event.
internal static class SomaSurfacePresentation
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void End(Camera camera) { }
}
#endif
