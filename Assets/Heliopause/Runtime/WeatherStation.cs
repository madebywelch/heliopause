using UnityEngine;

namespace Heliopause
{
    public sealed class WeatherStation : MonoBehaviour
    {
        public Weather weather;
        public Transform vane;
        Quaternion bind;
        float angle, rate;

        public void Place()
        {
            var p=ShoreBuilder.RecorderPosition;
            // The dock opens toward the boarding stair. Both positions use the
            // local tangent frame, independent of the ship's current attitude.
            var stair=ShoreBuilder.Stair;
            var outward=new Vector3(p.x-stair.x,0,p.z-stair.y);
            transform.SetLocalPositionAndRotation(p,Quaternion.LookRotation(outward));
        }

        void Awake() => bind=vane.localRotation;
        void OnEnable() => Place();

        void LateUpdate()
        {
            if(Time.deltaTime<=0) return;
            var wind=Quaternion.Inverse(transform.localRotation)*weather.Airflow.Wind;
            if(wind.sqrMagnitude<.04f) { rate=0; return; }
            float target=Mathf.Atan2(wind.x,wind.z)*Mathf.Rad2Deg;
            float lag=Mathf.Lerp(.72f,.14f,Mathf.Clamp01(wind.magnitude/16));
            angle=Mathf.SmoothDampAngle(angle,target,ref rate,lag,270);
            vane.localRotation=Quaternion.AngleAxis(angle,Vector3.up)*bind;
        }
    }
}
