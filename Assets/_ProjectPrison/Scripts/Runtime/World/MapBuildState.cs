using System.Collections.Generic;
using UnityEngine;

namespace ProjectPrison.World
{
    /// <summary>
    /// Bookkeeping of the editor map builder: original map objects it switched off (for example a wall tile replaced
    /// by the vent grate frame). A rebuild switches them back on before it regenerates the gameplay layer.
    /// </summary>
    public sealed class MapBuildState : MonoBehaviour
    {
        public List<GameObject> disabledObjects = new List<GameObject>();
    }
}
