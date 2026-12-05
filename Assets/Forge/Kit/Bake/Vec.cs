// Forge.Kit.Bake: small value types so the bake has no UnityEngine dependency.
// The Unity adapter (Kit/Unity/MeshDataUnity.cs) converts these to Vector2/3/4.
using System;

namespace Forge.Kit.Bake
{
    [Serializable]
    public struct Vec2
    {
        public float x, y;
        public Vec2(float x, float y) { this.x = x; this.y = y; }
        public Vec2(double x, double y) { this.x = (float)x; this.y = (float)y; }
        public override string ToString() { return "(" + x + ", " + y + ")"; }
    }

    [Serializable]
    public struct Vec3
    {
        public float x, y, z;
        public Vec3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public Vec3(double x, double y, double z) { this.x = (float)x; this.y = (float)y; this.z = (float)z; }
        public double Length { get { return Math.Sqrt((double)x * x + (double)y * y + (double)z * z); } }
        public Vec3 Normalized()
        {
            double l = Length; if (l == 0) l = 1;
            return new Vec3(x / l, y / l, z / l);
        }
        public static Vec3 operator +(Vec3 a, Vec3 b) { return new Vec3(a.x + b.x, a.y + b.y, a.z + b.z); }
        public static Vec3 operator -(Vec3 a, Vec3 b) { return new Vec3(a.x - b.x, a.y - b.y, a.z - b.z); }
        public static Vec3 operator *(Vec3 a, float k) { return new Vec3(a.x * k, a.y * k, a.z * k); }
        public static Vec3 Cross(Vec3 u, Vec3 v) { return new Vec3(u.y * v.z - u.z * v.y, u.z * v.x - u.x * v.z, u.x * v.y - u.y * v.x); }
        public static float Dot(Vec3 a, Vec3 b) { return a.x * b.x + a.y * b.y + a.z * b.z; }
        public override string ToString() { return "(" + x + ", " + y + ", " + z + ")"; }
    }

    [Serializable]
    public struct Vec4
    {
        public float x, y, z, w;
        public Vec4(float x, float y, float z, float w) { this.x = x; this.y = y; this.z = z; this.w = w; }
        public override string ToString() { return "(" + x + ", " + y + ", " + z + ", " + w + ")"; }
    }
}
