using Android.Graphics;
using Android.Views;

namespace Com.Vlbor.TouchImageView;

public interface IOnTouchCoordinatesListener
{
	void OnTouchCoordinate(View? view, MotionEvent ev, PointF bitmapPoint);
}