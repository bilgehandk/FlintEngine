using System;
using Flint.Core;
using UnityEngine;

namespace Flint.Host
{
    /// <summary>Makes a Unity camera show a <see cref="Camera2D"/>.</summary>
    public static class CameraDriver
    {
        /// <summary>
        /// Sets projection, size, position and rotation. The camera keeps its depth if it already looks at the plane
        /// from the front, and moves to z = -10 otherwise.
        /// </summary>
        public static void Apply(Camera target, in Camera2D camera)
        {
            if (target == null) throw new ArgumentNullException(nameof(target));
            target.orthographic = true;
            target.orthographicSize = camera.HalfHeight;
            var transform = target.transform;
            var depth = transform.position.z;
            transform.SetPositionAndRotation(
                new Vector3(camera.Center.x, camera.Center.y, depth < 0 ? depth : -10), Quaternion.identity);
        }
    }
}
