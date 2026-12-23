using System;
using UnityEngine;

namespace Musou
{
    /// <summary>Поправка к обычному кадру. Поправки от разных причин (бег, удары) просто складываются.</summary>
    [Serializable]
    public struct CameraFrame
    {
        [Tooltip("Дистанция, м: плюс — дальше")] public float distance;
        [Tooltip("Облёт по вертикали, градусы: плюс — камера выше и смотрит вниз, минус — ниже и смотрит вверх")] public float tilt;
        [Tooltip("Облёт вбок, градусы: плюс — камера уходит вправо, героиня остаётся в центре")] public float swing;
        [Tooltip("Сдвиг без поворота, м: вправо, вверх, вперёд")] public Vector3 shift;
        [Tooltip("Кивок, градусы: плюс — вниз")] public float nod;
        [Tooltip("Крен, градусы: плюс — против часовой")] public float roll;
        [Tooltip("Угол обзора, градусы: плюс — шире")] public float fov;

        public static CameraFrame operator +(CameraFrame a, CameraFrame b)
        {
            a.distance += b.distance;
            a.tilt += b.tilt;
            a.swing += b.swing;
            a.shift += b.shift;
            a.nod += b.nod;
            a.roll += b.roll;
            a.fov += b.fov;
            return a;
        }

        public static CameraFrame operator *(CameraFrame a, float k)
        {
            a.distance *= k;
            a.tilt *= k;
            a.swing *= k;
            a.shift *= k;
            a.nod *= k;
            a.roll *= k;
            a.fov *= k;
            return a;
        }

        /// <summary>
        /// Тот же кадр, если героиня стоит к камере под углом turn. Право и лево заданы от героини:
        /// когда она рубит в сторону камеры, на экране всё должно пойти зеркально.
        /// </summary>
        public CameraFrame Turned(float turn)
        {
            CameraFrame frame = this;
            float side = Mathf.Cos(turn * Mathf.Deg2Rad);
            // Удар поперёк кадра креном не читается, но совсем без него пропадает вес. Половину оставляем.
            side = side < 0f ? Mathf.Min(side, -0.5f) : Mathf.Max(side, 0.5f);
            frame.shift = Quaternion.Euler(0f, turn, 0f) * shift;
            frame.swing *= side;
            frame.roll *= side;
            return frame;
        }
    }

    /// <summary>Причина, по которой камера отходит от обычного кадра. Собирает их CameraReactions.</summary>
    public interface ICameraReaction
    {
        /// <param name="dt">Меньше нуля — камеру поставили заново, надо забыть прошлое.</param>
        void React(PlayerCamera look, float dt, ref CameraFrame frame);
    }

    /// <summary>Пружины с точным решением: ведут себя одинаково при любой частоте кадров.</summary>
    public static class CameraSpring
    {
        public static void Step(ref float value, ref float speed, float target, float rate, float damping, float dt)
        {
            Weights(rate, damping, dt, out float keep, out float pass, out float pull, out float fade);
            float x = value - target, v = speed;
            value = target + x * keep + v * pass;
            speed = v * fade - x * pull;
        }

        public static void Step(ref CameraFrame value, ref CameraFrame speed, CameraFrame target, float rate, float damping, float dt)
        {
            Weights(rate, damping, dt, out float keep, out float pass, out float pull, out float fade);
            CameraFrame x = value + target * -1f, v = speed;
            value = target + x * keep + v * pass;
            speed = v * fade + x * -pull;
        }

        /// <summary>На сколько пружина отлетает от толчка в единицу скорости.</summary>
        public static float KickPeak(float rate, float damping)
        {
            return Mathf.Exp(-damping / Mathf.Sqrt(1f - damping * damping) * Mathf.Acos(damping)) / (2f * Mathf.PI * rate);
        }

        private static void Weights(float rate, float damping, float dt, out float keep, out float pass, out float pull, out float fade)
        {
            float w = 2f * Mathf.PI * rate;
            float wd = w * Mathf.Sqrt(1f - damping * damping);
            float e = Mathf.Exp(-damping * w * dt), c = Mathf.Cos(wd * dt), s = Mathf.Sin(wd * dt) / wd;
            keep = e * (c + damping * w * s);
            pass = e * s;
            pull = e * w * w * s;
            fade = e * (c - damping * w * s);
        }
    }
}
