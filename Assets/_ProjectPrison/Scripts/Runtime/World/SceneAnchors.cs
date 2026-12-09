using System.Collections.Generic;
using ProjectPrison.Domain.Access;
using ProjectPrison.Domain.Escapes;
using ProjectPrison.Domain.Items;
using Unity.Netcode;
using UnityEngine;

namespace ProjectPrison.World
{
    /// <summary>Fixed scene anchors used by the host and the presentation.</summary>
    public sealed class SceneAnchors : MonoBehaviour
    {
        public static SceneAnchors Instance { get; private set; }

        public Transform executionChair;
        public Transform executionCamera;
        public Transform detentionPoint;
        public Transform ventEntry;
        public Transform ventExit;
        public Transform coopGate;
        public Transform coopExit;
        public Transform gateEntry;
        public Transform gateExit;
        public Transform maintEntry;
        public Transform maintExit;

        private void OnEnable() => Instance = this;
        private void OnDisable()
        {
            if (Instance == this) Instance = null;
        }
    }
}
