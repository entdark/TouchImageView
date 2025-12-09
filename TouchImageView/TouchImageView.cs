using Android.Content;
using Android.Content.Res;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.OS;
using Android.Runtime;
using Android.Util;
using Android.Views;
using Android.Views.Animations;

using AndroidX.AppCompat.Widget;
using AndroidX.Core.OS;

using Orientation = Android.Content.Res.Orientation;

namespace Com.Vlbor.TouchImageView;

[Register("com.vlbor.touchimageview.TouchImageView")]
public class TouchImageView : AppCompatImageView
{
	protected const float DefaultSuperMinMultiplier = 0.75f;
	protected const float DefaultSuperMaxMultiplier = 1.25f;

	protected const int DefaultZoomTime = 200;

	public const float AutomaticMinZoom = -1.0f;

	protected Matrix? touchMatrix, prevMatrix;
	protected float[]? floatMatrix;
	protected ScaleType? touchScaleType;

	protected ImageActionState imageActionState;
	
	protected float userSpecifiedMinScale = 0.0f;
	protected float minScale = 0.0f;
	protected bool maxScaleIsSetByMultiplier = false;
	protected float maxScaleMultiplier = 0.0f;
	protected float maxScale = 0.0f;

	protected bool orientationJustChanged = false;
	protected Orientation orientation = Orientation.Undefined;
	
	protected bool imageRenderedAtLeastOnce = false;
	protected bool onDrawReady = false;

	protected int viewWidth, viewHeight, prevViewWidth, prevViewHeight;
	protected float matchViewWidth, matchViewHeight, prevMatchViewWidth, prevMatchViewHeight;

	protected ZoomVariables? delayedZoomVariables;

	protected Fling? fling;
	protected ScaleGestureDetector? scaleDetector;
	protected GestureDetector? gestureDetector;

	protected IOnTouchCoordinatesListener? touchCoordinatesListener = null;
	protected GestureDetector.IOnDoubleTapListener? doubleTapListener = null;
	protected IOnTouchListener? userTouchListener = null;
	protected IOnTouchImageViewListener? touchImageViewListener = null;

	protected virtual float SuperMinScale => SuperMinMultiplier * minScale;
	protected virtual float SuperMaxScale => SuperMaxMultiplier * maxScale;

	protected virtual float ImageWidth => matchViewWidth * CurrentZoom;
	protected virtual float ImageHeight => matchViewHeight * CurrentZoom;

	public virtual float ScaledImageWidth => ImageWidth;
	public virtual float ScaledImageHeight => ImageHeight;

	public virtual float SuperMinMultiplier { get; set; } = DefaultSuperMinMultiplier;
	public virtual float SuperMaxMultiplier { get; set; } = DefaultSuperMaxMultiplier;
	public virtual float CurrentZoom { get; protected set; }
	public virtual bool IsZoomEnabled { get; set; } = true;
	public virtual bool IsSuperZoomEnabled { get; set; } = true;
	public virtual bool IsRotateImageToFitScreen { get; set; } = false;
	public virtual float DoubleTapScale { get; set; } = 0.0f;

	public virtual FixedPixel OrientationChangeFixedPixel { get; set; } = FixedPixel.Center;
	public virtual FixedPixel ViewSizeChangeFixedPixel { get; set; } = FixedPixel.Center;

	public virtual bool IsZoomed => CurrentZoom != 1.0f;

	protected int zoomTime = DefaultZoomTime;
	public virtual int ZoomTime
	{
		get => zoomTime;
		set => zoomTime = Math.Clamp(value, 1, int.MaxValue);
	}

	public virtual RectF ZoomedRect
	{
		get
		{
			if (touchScaleType == ScaleType.FitXy)
				throw new Java.Lang.UnsupportedOperationException("ZoomedRect is not supported with FitXy ScaleType");

			var topLeft = TransformCoordTouchToBitmap(0.0f, 0.0f, true);
			var bottomRight = TransformCoordTouchToBitmap(viewWidth, viewHeight, true);
			var drawable = Drawable;
			int w = GetDrawableWidth(drawable!),
				h = GetDrawableHeight(drawable!);
			return new RectF(topLeft.X / w, topLeft.Y / h, bottomRight.X / w, bottomRight.Y / h);
		}
	}

	public virtual float MinZoom
	{
		get => minScale;
		set
		{
			userSpecifiedMinScale = value;
			if (value == AutomaticMinZoom)
			{
				if (touchScaleType == ScaleType.Center || touchScaleType == ScaleType.CenterCrop)
				{
					var drawable = Drawable;
					int drawableWidth = GetDrawableWidth(drawable!),
						drawableHeight = GetDrawableHeight(drawable!);
					if (drawable != null && drawableWidth > 0 && drawableHeight > 0)
					{
						float widthRatio = (float)viewWidth / drawableWidth,
							heightRatio = (float)viewHeight / drawableHeight;
						if (touchScaleType == ScaleType.Center)
							minScale = Math.Min(widthRatio, heightRatio);
						else
							minScale = Math.Min(widthRatio, heightRatio) / Math.Max(widthRatio, heightRatio);
					}
				}
				else
				{
					minScale = 1.0f;
				}
			}
			else
			{
				minScale = userSpecifiedMinScale;
			}

			if (maxScaleIsSetByMultiplier)
				SetMaxZoomRatio(maxScaleMultiplier);
		}
	}

	public virtual float MaxZoom
	{
		get => maxScale;
		set
		{
			maxScale = value;
			maxScaleIsSetByMultiplier = false;
		}
	}

	public virtual PointF ScrollPosition
	{
		get
		{
			var drawable = Drawable;
			if (drawable == null)
				return new PointF(0.5f, 0.5f);

			int drawableWidth = GetDrawableWidth(drawable!),
				drawableHeight = GetDrawableHeight(drawable!);

			var point = TransformCoordTouchToBitmap(viewWidth * 0.5f, viewHeight * 0.5f, true);
			point.X /= drawableWidth;
			point.Y /= drawableHeight;
			return point;
		}
	}

	public override Matrix ImageMatrix {
		get => base.ImageMatrix;
		set {
			base.ImageMatrix = value;
			ImageMatrixChanged?.Invoke(this, EventArgs.Empty);
		}
	}

	public event EventHandler? ImageMatrixChanged;

	public TouchImageView(Context context) : base(context)
	{
		Initialize();
	}

	public TouchImageView(Context context, IAttributeSet attrs) : base(context, attrs)
	{
		Initialize();
	}

	public TouchImageView(Context context, IAttributeSet attrs, int defStyle) : base(context, attrs, defStyle)
	{
		Initialize();
	}

	protected virtual void Initialize()
	{
		base.Clickable = true;
		orientation = Resources!.Configuration!.Orientation;
		scaleDetector = new ScaleGestureDetector(Context!, new ScaleListener(this));
		gestureDetector = new GestureDetector(Context, new GestureListener(this));
		touchMatrix = new Matrix();
		prevMatrix = new Matrix();
		floatMatrix = new float[9];
		touchScaleType = ScaleType.FitCenter;
		CurrentZoom = 1.0f;
		minScale = 1.0f;
		maxScale = 3.0f;
		ApplyTouchMatrix();
		SetScaleType(ScaleType.Matrix!);
		SetState(ImageActionState.None);
		onDrawReady = false;
		base.SetOnTouchListener(new PrivateOnTouchListener(this));
	}

	public override void SetOnTouchListener(IOnTouchListener? onTouchListener)
	{
		userTouchListener = onTouchListener;
	}

	public virtual void SetOnTouchImageViewListener(IOnTouchImageViewListener? onTouchImageViewListener)
	{
		touchImageViewListener = onTouchImageViewListener;
	}

	public virtual void SetOnDoubleTapListener(GestureDetector.IOnDoubleTapListener? onDoubleTapListener)
	{
		doubleTapListener = onDoubleTapListener;
	}

	public virtual void SetOnTouchImageViewListener(IOnTouchCoordinatesListener? onTouchCoordinatesListener)
	{
		touchCoordinatesListener = onTouchCoordinatesListener;
	}

	public override void SetImageResource(int resId)
	{
		imageRenderedAtLeastOnce = false;
		base.SetImageResource(resId);
		SavePreviousImageValues();
		FitImageToView();
	}

	public override void SetImageBitmap(Bitmap? bm)
	{
		imageRenderedAtLeastOnce = false;
		base.SetImageBitmap(bm);
		SavePreviousImageValues();
		FitImageToView();
	}

	public override void SetImageDrawable(Drawable? drawable)
	{
		imageRenderedAtLeastOnce = false;
		base.SetImageDrawable(drawable);
		SavePreviousImageValues();
		FitImageToView();
	}

	public override void SetImageURI(global::Android.Net.Uri? uri)
	{
		imageRenderedAtLeastOnce = false;
		base.SetImageURI(uri);
		SavePreviousImageValues();
		FitImageToView();
	}

	public override void SetScaleType(ScaleType? type)
	{
		if (type == ScaleType.Matrix)
		{
			base.SetScaleType(ScaleType.Matrix);
		}
		else
		{
			touchScaleType = type;
			if (onDrawReady)
				SetZoom(this);
		}
	}

	public override ScaleType? GetScaleType()
	{
		return touchScaleType;
	}

	protected virtual void SavePreviousImageValues()
	{
		if (viewHeight != 0 && viewWidth != 0)
		{
			touchMatrix!.GetValues(floatMatrix);
			prevMatrix!.SetValues(floatMatrix);
			prevMatchViewWidth = matchViewWidth;
			prevMatchViewHeight = matchViewHeight;
			prevViewWidth = viewWidth;
			prevViewHeight = viewHeight;
		}
	}

	protected override IParcelable OnSaveInstanceState()
	{
		var bundle = new Bundle();
		bundle.PutParcelable("parent", base.OnSaveInstanceState());
		bundle.PutInt("orientation", (int)orientation);
		bundle.PutFloat("saveScale", CurrentZoom);
		bundle.PutFloat("matchViewWidth", matchViewWidth);
		bundle.PutFloat("matchViewHeight", matchViewHeight);
		bundle.PutInt("viewWidth", viewWidth);
		bundle.PutInt("viewHeight", viewHeight);
		touchMatrix!.GetValues(floatMatrix);
		bundle.PutFloatArray("matrix", floatMatrix);
		bundle.PutBoolean("imageRendered", imageRenderedAtLeastOnce);
		bundle.PutInt("viewSizeChangeFixedPixel", (int)ViewSizeChangeFixedPixel);
		bundle.PutInt("orientationChangeFixedPixel", (int)OrientationChangeFixedPixel);
		return bundle;
	}

	protected override void OnRestoreInstanceState(IParcelable? state)
	{
		if (state is not Bundle bundle)
		{
			base.OnRestoreInstanceState(state);
			return;
		}

		base.OnRestoreInstanceState(BundleCompat.GetParcelable(bundle, "parent", Java.Lang.Class.FromType(typeof(IParcelable))) as IParcelable);
		CurrentZoom = bundle.GetFloat("saveScale");
		floatMatrix = bundle.GetFloatArray("matrix");
		prevMatrix!.SetValues(floatMatrix);
		prevMatchViewWidth = bundle.GetFloat("matchViewWidth");
		prevMatchViewHeight = bundle.GetFloat("matchViewHeight");
		prevViewWidth = bundle.GetInt("viewWidth");
		prevViewHeight = bundle.GetInt("viewHeight");
		imageRenderedAtLeastOnce = bundle.GetBoolean("imageRendered");
		ViewSizeChangeFixedPixel = (FixedPixel)bundle.GetInt("viewSizeChangeFixedPixel");
		OrientationChangeFixedPixel = (FixedPixel)bundle.GetInt("orientationChangeFixedPixel");
		var oldOrientation = (Orientation)bundle.GetInt("orientation");
		if (orientation != oldOrientation)
			orientationJustChanged = true;
	}

	protected override void OnDraw(Canvas? canvas)
	{
		onDrawReady = true;
		imageRenderedAtLeastOnce = true;
		if (delayedZoomVariables != null)
		{
			SetZoom(delayedZoomVariables.Scale, delayedZoomVariables.FocusX, delayedZoomVariables.FocusY, delayedZoomVariables.ScaleType);
			delayedZoomVariables = null;
		}
		base.OnDraw(canvas);
	}

	protected override void OnConfigurationChanged(Configuration? newConfig)
	{
		base.OnConfigurationChanged(newConfig);
		var newOrientation = Resources!.Configuration!.Orientation;
		if (newOrientation != orientation)
		{
			orientationJustChanged = true;
			orientation = newOrientation;
		}
		SavePreviousImageValues();
	}

	protected virtual void ApplyTouchMatrix()
	{
		ImageMatrix = touchMatrix!;
	}

	public virtual void SetMaxZoomRatio(float max)
	{
		maxScaleMultiplier = max;
		maxScale = minScale * maxScaleMultiplier;
		maxScaleIsSetByMultiplier = true;
	}

	public virtual void ResetZoom()
	{
		CurrentZoom = 1.0f;
		FitImageToView();
	}

	public virtual void ResetZoomAnimated()
	{
		SetZoomAnimated(1.0f, 0.5f, 0.5f);
	}

	public virtual void SetZoom(float scale)
	{
		SetZoom(scale, 0.5f, 0.5f);
	}

	public virtual void SetZoom(float scale, float focusX, float focusY)
	{
		SetZoom(scale, focusX, focusY, touchScaleType);
	}

	public virtual void SetZoom(float scale, float focusX, float focusY, ScaleType? scaleType)
	{
		if (!onDrawReady)
		{
			delayedZoomVariables = new ZoomVariables(scale, focusX, focusY, scaleType);
			return;
		}

		if (userSpecifiedMinScale == AutomaticMinZoom)
		{
			MinZoom = AutomaticMinZoom;
			if (CurrentZoom < minScale)
				CurrentZoom = minScale;
		}

		if (scaleType != touchScaleType)
			SetScaleType(scaleType);

		ResetZoom();
		ScaleImage(scale, viewWidth * 0.5f, viewHeight * 0.5f, IsSuperZoomEnabled);
		touchMatrix!.GetValues(floatMatrix);
		floatMatrix![Matrix.MtransX] = -((focusX * ImageWidth) - (viewWidth * 0.5f));
		floatMatrix[Matrix.MtransY] = -((focusY * ImageHeight) - (viewHeight * 0.5f));
		touchMatrix.SetValues(floatMatrix);
		FixTrans();
		SavePreviousImageValues();
		ApplyTouchMatrix();
	}

	public virtual void SetZoom(TouchImageView imageSource)
	{
		var center = imageSource.ScrollPosition;
		SetZoom(imageSource.CurrentZoom, center.X, center.Y, imageSource.GetScaleType());
	}

	protected virtual bool OrientationMismatch(Drawable drawable)
	{
		return (viewWidth > viewHeight) != (drawable.IntrinsicWidth > drawable.IntrinsicHeight);
	}

	protected virtual int GetDrawableWidth(Drawable drawable)
	{
		if (OrientationMismatch(drawable) && IsRotateImageToFitScreen)
			return drawable.IntrinsicHeight;
		else
			return drawable.IntrinsicWidth;
	}

	protected virtual int GetDrawableHeight(Drawable drawable)
	{
		if (OrientationMismatch(drawable) && IsRotateImageToFitScreen)
			return drawable.IntrinsicWidth;
		else
			return drawable.IntrinsicHeight;
	}

	public virtual void SetScrollPosition(float focusX, float focusY)
	{
		SetZoom(CurrentZoom, focusX, focusY);
	}

	protected virtual void FixTrans()
	{
		touchMatrix!.GetValues(floatMatrix);
		float transX = floatMatrix![Matrix.MtransX],
			transY = floatMatrix[Matrix.MtransY];

		float offset = 0.0f;
		if (IsRotateImageToFitScreen && OrientationMismatch(Drawable!))
			offset = ImageWidth;

		float fixTransX = GetFixTrans(transX, viewWidth, ImageWidth, offset),
			fixTransY = GetFixTrans(transY, viewHeight, ImageHeight, 0.0f);
		touchMatrix.PostTranslate(fixTransX, fixTransY);
	}

	protected virtual void FixScaleTrans()
	{
		FixTrans();
		touchMatrix!.GetValues(floatMatrix);
		if (ImageWidth < viewWidth)
		{
			float xOffset = (viewWidth - ImageWidth) * 0.5f;
			if (IsRotateImageToFitScreen && OrientationMismatch(Drawable!))
				xOffset += ImageWidth;

			floatMatrix![Matrix.MtransX] = xOffset;
		}

		if (ImageHeight < viewHeight)
			floatMatrix![Matrix.MtransY] = (viewHeight - ImageHeight) * 0.5f;

		touchMatrix.SetValues(floatMatrix);
	}

	protected virtual float GetFixTrans(float trans, float viewSize, float contentSize, float offset)
	{
		float minTrans, maxTrans;

		if (contentSize <= viewSize)
		{
			minTrans = offset;
			maxTrans = offset + viewSize - contentSize;
		}
		else
		{
			minTrans = offset + viewSize - contentSize;
			maxTrans = offset;
		}

		if (trans < minTrans)
			return -trans + minTrans;
		else if (trans > maxTrans)
			return -trans + maxTrans;

		return 0.0f;
	}

	protected virtual float GetFixDragTrans(float delta, float viewSize, float contentSize)
	{
		if (contentSize <= viewSize)
			return 0.0f;
		else
			return delta;
	}

	protected override void OnMeasure(int widthMeasureSpec, int heightMeasureSpec)
	{
		var drawable = Drawable;

		if (drawable == null || drawable.IntrinsicWidth == 0 || drawable.IntrinsicHeight == 0)
		{
			SetMeasuredDimension(0, 0);
			return;
		}

		int drawableWidth = GetDrawableWidth(drawable),
			drawableHeight = GetDrawableHeight(drawable),
			widthSize = MeasureSpec.GetSize(widthMeasureSpec),
			heightSize = MeasureSpec.GetSize(heightMeasureSpec);
		var widthMode = MeasureSpec.GetMode(widthMeasureSpec);
		var heightMode = MeasureSpec.GetMode(heightMeasureSpec);
		int totalViewWidth = SetViewSize(widthMode, widthSize, drawableWidth),
			totalViewHeight = SetViewSize(heightMode, heightSize, drawableHeight);

		if (!orientationJustChanged)
			SavePreviousImageValues();

		SetMeasuredDimension(totalViewWidth, totalViewHeight);
	}

	protected override void OnSizeChanged(int w, int h, int oldw, int oldh)
	{
		base.OnSizeChanged(w, h, oldw, oldh);
		viewWidth = w - PaddingLeft - PaddingRight;
		viewHeight = h - PaddingTop - PaddingBottom;
		FitImageToView();
	}

	protected virtual int SetViewSize(MeasureSpecMode mode, int size, int drawableSize)
	{
		return mode switch
		{
			MeasureSpecMode.Exactly => size,
			MeasureSpecMode.AtMost => Math.Min(drawableSize, size),
			MeasureSpecMode.Unspecified => drawableSize,
			_ => size,
		};
	}

	protected virtual void FitImageToView()
	{
		var fixedPixel = orientationJustChanged ? OrientationChangeFixedPixel : ViewSizeChangeFixedPixel;
		orientationJustChanged = false;

		var drawable = Drawable;

		if (drawable == null || drawable.IntrinsicWidth == 0 || drawable.IntrinsicHeight == 0)
			return;

		if (touchMatrix == null || prevMatrix == null)
			return;

		if (userSpecifiedMinScale == AutomaticMinZoom)
		{
			MinZoom = AutomaticMinZoom;
			if (CurrentZoom < minScale)
				CurrentZoom = minScale;
		}

		int drawableWidth = GetDrawableWidth(drawable),
			drawableHeight = GetDrawableHeight(drawable);

		float scaleX = (float)viewWidth / drawableWidth,
			scaleY = (float)viewHeight / drawableHeight;

		if (touchScaleType == ScaleType.Center)
			scaleX = scaleY = 1.0f;
		else if (touchScaleType == ScaleType.CenterCrop)
			scaleX = scaleY = Math.Max(scaleX, scaleY);
		else if (touchScaleType == ScaleType.CenterInside)
			scaleX = scaleY = Math.Min(1.0f, Math.Min(scaleX, scaleY));
		else if (touchScaleType == ScaleType.FitCenter || touchScaleType == ScaleType.FitStart || touchScaleType == ScaleType.FitEnd)
			scaleX = scaleY = Math.Min(scaleX, scaleY);
		else if (touchScaleType == ScaleType.FitXy)
		{
		}

		float redundantXSpace = viewWidth - (scaleX * drawableWidth),
			redundantYSpace = viewHeight - (scaleY * drawableHeight);

		matchViewWidth = viewWidth - redundantXSpace;
		matchViewHeight = viewHeight - redundantYSpace;
		if (!IsZoomed && !imageRenderedAtLeastOnce)
		{
			if (IsRotateImageToFitScreen && OrientationMismatch(drawable))
			{
				touchMatrix.SetRotate(90.0f);
				touchMatrix.PostTranslate(drawableWidth, 0.0f);
				touchMatrix.PostScale(scaleX, scaleY);
			}
			else
			{
				touchMatrix.SetScale(scaleX, scaleY);
			}
			if (touchScaleType == ScaleType.FitStart)
			{
				touchMatrix.PostTranslate(0.0f, 0.0f);
			}
			else if (touchScaleType == ScaleType.FitEnd)
			{
				touchMatrix.PostTranslate(redundantXSpace, redundantYSpace);
			}
			else
			{
				touchMatrix.PostTranslate(redundantXSpace * 0.5f, redundantYSpace * 0.5f);
			}
			CurrentZoom = 1.0f;
		}
		else
		{
			if (prevMatchViewWidth == 0.0f || prevMatchViewHeight == 0.0f)
				SavePreviousImageValues();

			prevMatrix.GetValues(floatMatrix);

			floatMatrix![Matrix.MscaleX] = matchViewWidth / drawableWidth * CurrentZoom;
			floatMatrix[Matrix.MscaleY] = matchViewHeight / drawableHeight * CurrentZoom;

			float transX = floatMatrix[Matrix.MtransX],
				transY = floatMatrix[Matrix.MtransY];

			float prevActualWidth = prevMatchViewWidth * CurrentZoom,
				actualWidth = ImageWidth;
			floatMatrix[Matrix.MtransX] = NewTranslationAfterChange(transX, prevActualWidth, actualWidth, prevViewWidth, viewWidth, drawableWidth, fixedPixel);

			float prevActualHeight = prevMatchViewHeight * CurrentZoom,
				actualHeight = ImageHeight;
			floatMatrix[Matrix.MtransY] = NewTranslationAfterChange(transY, prevActualHeight, actualHeight, prevViewHeight, viewHeight, drawableHeight, fixedPixel);

			touchMatrix.SetValues(floatMatrix);
		}
		FixTrans();
		ApplyTouchMatrix();
	}

	protected virtual float NewTranslationAfterChange(float trans, float prevImageSize, float imageSize, int prevViewSize, int viewSize, int drawableSize, FixedPixel sizeChangeFixedPixel)
	{
		if (imageSize < viewSize)
		{
			return (viewSize - (drawableSize * floatMatrix![Matrix.MscaleX])) * 0.5f;
		}
		else if (trans > 0.0f)
		{
			return -((imageSize - viewSize) * 0.5f);
		}
		else
		{
			float fixedPixelPositionInView = sizeChangeFixedPixel switch
			{
				FixedPixel.BottomRight => 1.0f,
				FixedPixel.TopLeft => 0.0f,
				_ => 0.5f
			};
			float fixedPixelPositionInImage = (-trans + (fixedPixelPositionInView * prevViewSize)) / prevImageSize;
			return -((fixedPixelPositionInImage * imageSize) - (viewSize * fixedPixelPositionInView));
		}
	}

	protected virtual void SetState(ImageActionState imageActionState)
	{
		this.imageActionState = imageActionState;
	}

	public override bool CanScrollHorizontally(int direction)
	{
		touchMatrix!.GetValues(floatMatrix);
		float x = floatMatrix![Matrix.MtransX];
		if (ImageWidth < viewWidth)
			return false;
		else if (x >= -1 && direction < 0)
			return false;
		else
			return (Math.Abs(x) + viewWidth + 1 < ImageWidth) || direction <= 0;
	}

	public override bool CanScrollVertically(int direction)
	{
		touchMatrix!.GetValues(floatMatrix);
		float y = floatMatrix![Matrix.MtransY];
		if (ImageHeight < viewHeight)
			return false;
		else if (y >= -1 && direction < 0)
			return false;
		else
			return (Math.Abs(y) + viewHeight + 1 < ImageHeight) || direction <= 0;
	}

	protected virtual void ScaleImage(double deltaScale, float focusX, float focusY, bool stretchImageToSuper)
	{
		double deltaScaleLocal = deltaScale;
		float lowerScale, upperScale;
		if (stretchImageToSuper)
		{
			lowerScale = SuperMinScale;
			upperScale = SuperMaxScale;
		}
		else
		{
			lowerScale = minScale;
			upperScale = maxScale;
		}

		float origScale = CurrentZoom;
		CurrentZoom *= (float)deltaScaleLocal;
		if (CurrentZoom > upperScale)
		{
			CurrentZoom = upperScale;
			deltaScaleLocal = (double)upperScale / origScale;
		}
		else if (CurrentZoom < lowerScale)
		{
			CurrentZoom = lowerScale;
			deltaScaleLocal = (double)lowerScale / origScale;
		}

		touchMatrix!.PostScale((float)deltaScaleLocal, (float)deltaScaleLocal, focusX, focusY);
		FixScaleTrans();
	}

	protected virtual PointF TransformCoordTouchToBitmap(float x, float y, bool clipToBitmap)
	{
		touchMatrix!.GetValues(floatMatrix);

		float origW = Drawable!.IntrinsicWidth,
			origH = Drawable.IntrinsicHeight,
			transX = floatMatrix![Matrix.MtransX],
			transY = floatMatrix[Matrix.MtransY],
			finalX = ((x - transX) * origW) / ImageWidth,
			finalY = ((y - transY) * origH) / ImageHeight;

		if (clipToBitmap)
		{
			finalX = Math.Clamp(finalX, 0.0f, origW);
			finalY = Math.Clamp(finalY, 0.0f, origH);
		}

		return new PointF(finalX, finalY);
	}

	protected virtual PointF TransformCoordBitmapToTouch(float bx, float by)
	{
		touchMatrix!.GetValues(floatMatrix);
		float origW = Drawable!.IntrinsicWidth,
			origH = Drawable.IntrinsicHeight,
			px = bx / origW,
			py = by / origH,
			finalX = floatMatrix![Matrix.MtransX] + (ImageWidth * px),
			finalY = floatMatrix[Matrix.MtransY] + (ImageHeight * py);
		return new PointF(finalX, finalY);
	}

	protected virtual void CompatPostOnAnimation(Java.Lang.IRunnable runnable)
	{
		PostOnAnimation(runnable);
	}

	public virtual void SetZoomAnimated(float scale, float focusX, float focusY)
	{
		SetZoomAnimated(scale, focusX, focusY, ZoomTime);
	}

	public virtual void SetZoomAnimated(float scale, float focusX, float focusY, int zoomTimeMs)
	{
		var animation = new AnimatedZoom(this, scale, new PointF(focusX, focusY), zoomTimeMs);
		CompatPostOnAnimation(animation);
	}

	public virtual void SetZoomAnimated(float scale, float focusX, float focusY, int zoomTimeMs, IOnZoomFinishedListener listener)
	{
		var animation = new AnimatedZoom(this, scale, new PointF(focusX, focusY), zoomTimeMs, listener);
		CompatPostOnAnimation(animation);
	}

	public virtual void SetZoomAnimated(float scale, float focusX, float focusY, IOnZoomFinishedListener listener)
	{
		var animation = new AnimatedZoom(this, scale, new PointF(focusX, focusY), listener: listener);
		CompatPostOnAnimation(animation);
	}

	protected class GestureListener(TouchImageView imageView) : GestureDetector.SimpleOnGestureListener
	{
		public override bool OnSingleTapConfirmed(MotionEvent ev)
		{
			return imageView.doubleTapListener?.OnSingleTapConfirmed(ev) ?? imageView.PerformClick();
		}

		public override void OnLongPress(MotionEvent ev)
		{
			imageView.PerformLongClick();
		}

		public override bool OnFling(MotionEvent? ev1, MotionEvent ev2, float velocityX, float velocityY)
		{
			imageView.fling?.CancelFling();
			imageView.fling = new Fling(imageView, (int)velocityX, (int)velocityY);
			imageView.CompatPostOnAnimation(imageView.fling);
			return base.OnFling(ev1, ev2, velocityX, velocityY);
		}

		public override bool OnDoubleTap(MotionEvent ev)
		{
			if (!imageView.IsZoomEnabled)
				return false;

			bool consumed = imageView.doubleTapListener?.OnDoubleTap(ev) ?? false;
			if (imageView.imageActionState == ImageActionState.None)
			{
				float maxZoomScale = imageView.DoubleTapScale == 0.0f ? imageView.maxScale : imageView.DoubleTapScale;
				float targetZoom = (imageView.CurrentZoom == imageView.minScale) ? maxZoomScale : imageView.minScale;
				var doubleTap = new DoubleTapZoom(imageView, targetZoom, ev.GetX(), ev.GetY(), false);
				imageView.CompatPostOnAnimation(doubleTap);
				consumed = true;
			}
			return consumed;
		}

		public override bool OnDoubleTapEvent(MotionEvent ev)
		{
			return imageView.doubleTapListener?.OnDoubleTapEvent(ev) ?? false;
		}
	}

	protected class PrivateOnTouchListener(TouchImageView imageView) : Java.Lang.Object, IOnTouchListener
	{
		protected readonly PointF last = new PointF();

		public virtual bool OnTouch(View? v, MotionEvent? ev)
		{
			if (imageView.Drawable == null)
			{
				imageView.SetState(ImageActionState.None);
				return false;
			}

			if (imageView.IsZoomEnabled)
				imageView.scaleDetector!.OnTouchEvent(ev!);
			imageView.gestureDetector!.OnTouchEvent(ev!);

			var curr = new PointF(ev!.GetX(), ev.GetY());

			if (imageView.imageActionState == ImageActionState.None || imageView.imageActionState == ImageActionState.Drag || imageView.imageActionState == ImageActionState.Fling)
			{
				switch (ev.Action)
				{
					case MotionEventActions.Down:
						last.Set(curr);
						imageView.fling?.CancelFling();
						imageView.SetState(ImageActionState.Drag);
						break;

					case MotionEventActions.Move:
						if (imageView.imageActionState == ImageActionState.Drag)
						{
							float dx = curr.X - last.X,
								dy = curr.Y - last.Y,
								fixTransX = imageView.GetFixDragTrans(dx, imageView.viewWidth, imageView.ImageWidth),
								fixTransY = imageView.GetFixDragTrans(dy, imageView.viewHeight, imageView.ImageHeight);
							imageView.touchMatrix!.PostTranslate(fixTransX, fixTransY);
							imageView.FixTrans();
							last.Set(curr.X, curr.Y);
						}
						break;

					case MotionEventActions.Up:
					case MotionEventActions.PointerUp:
						imageView.SetState(ImageActionState.None);
						break;
				}
			}

			imageView.touchCoordinatesListener?.OnTouchCoordinate(v, ev, imageView.TransformCoordTouchToBitmap(ev.GetX(), ev.GetY(), true));

			imageView.ApplyTouchMatrix();

			imageView.userTouchListener?.OnTouch(v, ev);
			imageView.touchImageViewListener?.OnMove();

			return true;
		}
	}

	protected class ScaleListener(TouchImageView imageView) : ScaleGestureDetector.SimpleOnScaleGestureListener
	{
		public override bool OnScaleBegin(ScaleGestureDetector detector)
		{
			imageView.SetState(ImageActionState.Zoom);
			return true;
		}

		public override bool OnScale(ScaleGestureDetector detector)
		{
			imageView.ScaleImage(detector.ScaleFactor, detector.FocusX, detector.FocusY, imageView.IsSuperZoomEnabled);
			imageView.touchImageViewListener?.OnMove();
			return true;
		}

		public override void OnScaleEnd(ScaleGestureDetector detector)
		{
			base.OnScaleEnd(detector);

			imageView.SetState(ImageActionState.None);

			bool animateToZoomBoundary = false;
			float targetZoom = imageView.CurrentZoom;

			if (imageView.CurrentZoom > imageView.maxScale)
			{
				targetZoom = imageView.maxScale;
				animateToZoomBoundary = true;

			}
			else if (imageView.CurrentZoom < imageView.minScale)
			{
				targetZoom = imageView.minScale;
				animateToZoomBoundary = true;
			}

			if (animateToZoomBoundary)
			{
				var doubleTap = new DoubleTapZoom(imageView, targetZoom, imageView.viewWidth * 0.5f, imageView.viewHeight * 0.5f, imageView.IsSuperZoomEnabled);
				imageView.CompatPostOnAnimation(doubleTap);
			}
		}
	}

	protected class DoubleTapZoom : Java.Lang.Object, Java.Lang.IRunnable
	{
		protected readonly TouchImageView imageView;
		protected readonly long startTime;
		protected readonly float startZoom, targetZoom;
		protected readonly float bitmapX, bitmapY;
		protected readonly bool stretchImageToSuper;
		protected readonly IInterpolator interpolator = new AccelerateDecelerateInterpolator();
		protected readonly PointF startTouch;
		protected readonly PointF endTouch;

		public DoubleTapZoom(TouchImageView imageView, float targetZoom, float focusX, float focusY, bool stretchImageToSuper)
		{
			this.imageView = imageView;
			this.imageView.SetState(ImageActionState.AnimateZoom);
			startTime = Java.Lang.JavaSystem.CurrentTimeMillis();
			startZoom = this.imageView.CurrentZoom;
			this.targetZoom = targetZoom;
			this.stretchImageToSuper = stretchImageToSuper;
			var bitmapPoint = this.imageView.TransformCoordTouchToBitmap(focusX, focusY, false);
			bitmapX = bitmapPoint.X;
			bitmapY = bitmapPoint.Y;

			startTouch = this.imageView.TransformCoordBitmapToTouch(bitmapX, bitmapY);
			endTouch = new PointF(this.imageView.viewWidth * 0.5f, this.imageView.viewHeight * 0.5f);
		}

		public virtual void Run()
		{
			if (imageView.Drawable == null)
			{
				imageView.SetState(ImageActionState.None);
				return;
			}

			float t = Interpolate();
			double deltaScale = CalculateDeltaScale(t);
			imageView.ScaleImage(deltaScale, bitmapX, bitmapY, stretchImageToSuper);
			TranslateImageToCenterTouchPosition(t);
			imageView.FixScaleTrans();
			imageView.ApplyTouchMatrix();

			imageView.touchImageViewListener?.OnMove();

			if (t < 1.0f)
				imageView.CompatPostOnAnimation(this);
			else
				imageView.SetState(ImageActionState.None);
		}

		protected virtual void TranslateImageToCenterTouchPosition(float t)
		{
			float targetX = startTouch.X + (t * (endTouch.X - startTouch.X)),
				targetY = startTouch.Y + (t * (endTouch.Y - startTouch.Y));
			var curr = imageView.TransformCoordBitmapToTouch(bitmapX, bitmapY);
			imageView.touchMatrix!.PostTranslate(targetX - curr.X, targetY - curr.Y);
		}

		protected virtual float Interpolate()
		{
			float dt = (float)(Java.Lang.JavaSystem.CurrentTimeMillis() - startTime) / this.imageView.ZoomTime;
			dt = Math.Min(1.0f, dt);
			return interpolator.GetInterpolation(dt);
		}

		protected virtual double CalculateDeltaScale(float t)
		{
			double zoom = startZoom + (t * (double)(targetZoom - startZoom));
			return zoom / imageView.CurrentZoom;
		}
	}

	protected class Fling : Java.Lang.Object, Java.Lang.IRunnable
	{
		protected readonly TouchImageView imageView;
		protected readonly OverScroller scroller;
		protected int currX, currY;

		public Fling(TouchImageView imageView, int velocityX, int velocityY)
		{
			this.imageView = imageView;
			this.imageView.SetState(ImageActionState.Fling);
			scroller = new OverScroller(this.imageView.Context);
			this.imageView.touchMatrix!.GetValues(this.imageView.floatMatrix);

			int startX = (int)this.imageView.floatMatrix![Matrix.MtransX],
				startY = (int)this.imageView.floatMatrix[Matrix.MtransY];
			int minX, maxX, minY, maxY;

			if (this.imageView.IsRotateImageToFitScreen && this.imageView.OrientationMismatch(this.imageView.Drawable!))
				startX -= (int)this.imageView.ImageWidth;

			if (this.imageView.ImageWidth > this.imageView.viewWidth)
			{
				minX = this.imageView.viewWidth - (int)this.imageView.ImageWidth;
				maxX = 0;
			}
			else
			{
				minX = maxX = startX;
			}

			if (this.imageView.ImageHeight > this.imageView.viewHeight)
			{
				minY = this.imageView.viewHeight - (int)this.imageView.ImageHeight;
				maxY = 0;
			}
			else
			{
				minY = maxY = startY;
			}

			scroller.Fling(startX, startY, velocityX, velocityY, minX, maxX, minY, maxY);
			currX = startX;
			currY = startY;
		}

		public virtual void CancelFling()
		{
			imageView.SetState(ImageActionState.None);
			scroller.ForceFinished(true);
		}

		public virtual void Run()
		{
			imageView.touchImageViewListener?.OnMove();

			if (scroller.IsFinished)
				return;

			if (scroller.ComputeScrollOffset())
			{
				int newX = scroller.CurrX,
					newY = scroller.CurrY,
					transX = newX - currX,
					transY = newY - currY;
				currX = newX;
				currY = newY;
				imageView.touchMatrix!.PostTranslate(transX, transY);
				imageView.FixTrans();
				imageView.ApplyTouchMatrix();
				imageView.CompatPostOnAnimation(this);
			}
		}
	}

	protected class AnimatedZoom : Java.Lang.Object, Java.Lang.IRunnable
	{
		protected readonly TouchImageView imageView;
		protected readonly int zoomTimeMillis;
		protected readonly long startTime;
		protected readonly float startZoom;
		protected readonly float targetZoom;
		protected readonly PointF startFocus;
		protected readonly PointF targetFocus;
		protected readonly IInterpolator interpolator = new DecelerateInterpolator();
		protected readonly IOnZoomFinishedListener? zoomFinishedListener;

		public AnimatedZoom(TouchImageView imageView, float targetZoom, PointF focus, int zoomTimeMillis = DefaultZoomTime, IOnZoomFinishedListener? listener = null)
		{
			this.imageView = imageView;
			this.imageView.SetState(ImageActionState.AnimateZoom);
			startTime = Java.Lang.JavaSystem.CurrentTimeMillis();
			startZoom = this.imageView.CurrentZoom;
			this.targetZoom = targetZoom;
			this.zoomTimeMillis = zoomTimeMillis;
			startFocus = this.imageView.ScrollPosition;
			targetFocus = focus;
			zoomFinishedListener = listener;
		}

		public virtual void Run()
		{
			float t = Interpolate();

			float nextZoom = startZoom + ((targetZoom - startZoom) * t),
				nextX = startFocus.X + ((targetFocus.X - startFocus.X) * t),
				nextY = startFocus.Y + ((targetFocus.Y - startFocus.Y) * t);
			imageView.SetZoom(nextZoom, nextX, nextY);

			if (t < 1.0f)
			{
				imageView.CompatPostOnAnimation(this);
			}
			else
			{
				imageView.SetState(ImageActionState.None);
				zoomFinishedListener?.OnZoomFinished();
			}
		}

		protected virtual float Interpolate()
		{
			float dt = (float)(Java.Lang.JavaSystem.CurrentTimeMillis() - startTime) / zoomTimeMillis;
			dt = Math.Min(1.0f, dt);
			return interpolator.GetInterpolation(dt);
		}
	}

	protected record ZoomVariables(float Scale, float FocusX, float FocusY, ScaleType? ScaleType);

	protected enum ImageActionState
	{
		None,
		Drag,
		Zoom,
		Fling,
		AnimateZoom
	}
}