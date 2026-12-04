using System;
using UnityEngine;

namespace CarRepair
{
    public sealed class AshfordWashGeometry : ScriptableObject
    {
        [Serializable] public struct Panel
        {
            public string owner;
            public bool painted, washOnly;
            public Mesh mesh;
        }
        [Serializable] public struct Zone
        {
            public Vector3[] points;
            public Vector3[] outward;
        }
        public string sourceSHA256;
        public Panel[] panels;
        public Zone[] zones;
    }
}
