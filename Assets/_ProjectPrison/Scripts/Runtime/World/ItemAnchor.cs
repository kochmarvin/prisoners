using System.Collections.Generic;
using ProjectPrison.Domain.Access;
using ProjectPrison.Domain.Escapes;
using ProjectPrison.Domain.Items;
using Unity.Netcode;
using UnityEngine;

namespace ProjectPrison.World
{
    /// <summary>Item spawn anchor. Token anchors are candidates the seed chooses from; fixed anchors always spawn their kind.</summary>
    public sealed class ItemAnchor : MonoBehaviour
    {
        public bool tokenCandidate;
        public ItemKind tokenKind = ItemKind.VentToken;
        public ItemKind fixedKind = ItemKind.None;
    }
}
