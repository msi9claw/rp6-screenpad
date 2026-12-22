package com.rp6lab.screenpadtouch;

import android.app.Activity;
import android.app.PendingIntent;
import android.content.BroadcastReceiver;
import android.content.Context;
import android.content.Intent;
import android.content.IntentFilter;
import android.content.pm.ActivityInfo;
import android.content.res.Configuration;
import android.graphics.Bitmap;
import android.graphics.BitmapFactory;
import android.media.MediaCodec;
import android.media.MediaCodecList;
import android.media.MediaFormat;
import android.hardware.usb.UsbAccessory;
import android.hardware.usb.UsbManager;
import android.os.Build;
import android.os.Bundle;
import android.os.Handler;
import android.os.HandlerThread;
import android.os.Looper;
import android.os.ParcelFileDescriptor;
import android.os.SystemClock;
import android.util.Log;
import android.view.InputDevice;
import android.view.KeyEvent;
import android.view.MotionEvent;
import android.view.Surface;
import android.view.SurfaceHolder;
import android.view.SurfaceView;
import android.view.ViewGroup;
import android.view.WindowManager;
import android.widget.ImageView;
import android.widget.LinearLayout;
import android.widget.TextView;

import java.io.FileDescriptor;
import java.io.FileInputStream;
import java.io.FileOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.nio.ByteBuffer;
import java.nio.charset.StandardCharsets;
import java.util.Locale;
import java.util.concurrent.ArrayBlockingQueue;
import java.util.concurrent.CountDownLatch;
import java.util.concurrent.TimeUnit;

public final class Probe extends Activity {
    private static final String ACTION_USB_PERMISSION =
            "com.rp6lab.screenpadtouch.USB_PERMISSION";
    private int finger = -1, touchX, touchY;

    @Override protected void onPause() {
        synchronized (inputStateLock) { finger = -1; }
        super.onPause();
    }
    private static final int FRAME_LENGTH = 37;
    private static final int READ_BUFFER_SIZE = 16 * 1024;
    private static final int MAX_JPEG_LENGTH = 2 * 1024 * 1024;
    private static final int MAX_AVC_LENGTH = 2 * 1024 * 1024;
    private static final int MAX_JPEG_WIDTH = 1920;
    private static final int MAX_JPEG_HEIGHT = 1080;
    private static final long IMAGE_ASSIGNMENT_TIMEOUT_MS = 3000;
    private static final long VIDEO_STREAM_TIMEOUT_MS = 2000;
    private static final long INPUT_STATUS_INTERVAL_MS = 200;

    private static final int BUTTON_DPAD_UP = 0x0001;
    private static final int BUTTON_DPAD_DOWN = 0x0002;
    private static final int BUTTON_DPAD_LEFT = 0x0004;
    private static final int BUTTON_DPAD_RIGHT = 0x0008;
    private static final int BUTTON_START = 0x0010;
    private static final int BUTTON_SELECT = 0x0020;
    private static final int BUTTON_L3 = 0x0040;
    private static final int BUTTON_R3 = 0x0080;
    private static final int BUTTON_L1 = 0x0100;
    private static final int BUTTON_R1 = 0x0200;
    private static final int BUTTON_A = 0x1000;
    private static final int BUTTON_B = 0x2000;
    private static final int BUTTON_X = 0x4000;
    private static final int BUTTON_Y = 0x8000;

    private UsbManager usbManager;
    private LinearLayout statusLayout;
    private TextView statusView;
    private ImageView imageView;
    private SurfaceView surfaceView;
    private AvcDisplay avcDisplay;
    private String connectionStatus = "상태: USB 액세서리 연결을 기다리는 중입니다.";
    private final Object inputStateLock = new Object();
    private final Object inputStatusLock = new Object();
    private final Handler mainHandler = new Handler(Looper.getMainLooper());
    private int keyButtons;
    private float hatX;
    private float hatY;
    private float stickX;
    private float stickY;
    private float stickZ;
    private float stickRz;
    private float triggerBrake;
    private float triggerGas;
    private boolean inputStatusUpdatePending;
    private long lastInputStatusUpdate;
    private final Runnable inputStatusUpdate = () -> {
        synchronized (inputStatusLock) {
            inputStatusUpdatePending = false;
            lastInputStatusUpdate = SystemClock.uptimeMillis();
        }
        renderStatus();
    };
    private UsbAccessory permissionAccessory;
    private boolean permissionRequestPending;
    private UsbAccessory activeAccessory;
    private ParcelFileDescriptor activeDescriptor;
    private Thread ioThread;
    private volatile long sessionId;
    private boolean receiverRegistered;
    private boolean imageStreaming;
    private boolean showingAvcSurface;
    private final Runnable streamTimeout = this::restoreStatusScreen;

    private final BroadcastReceiver accessoryReceiver = new BroadcastReceiver() {
        @Override
        public void onReceive(Context context, Intent intent) {
            String action = intent.getAction();
            if (ACTION_USB_PERMISSION.equals(action)) {
                handlePermissionResult(intent);
            } else if (UsbManager.ACTION_USB_ACCESSORY_DETACHED.equals(action)) {
                handleDetach(accessoryFrom(intent));
            }
        }
    };

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);
        usbManager = (UsbManager) getSystemService(Context.USB_SERVICE);
        avcDisplay = new AvcDisplay();
        int initialOrientation = getResources().getConfiguration().orientation;
        setRequestedOrientation(ActivityInfo.SCREEN_ORIENTATION_LANDSCAPE);
        createStatusView();
        registerAccessoryReceiver();
        if (initialOrientation != Configuration.ORIENTATION_LANDSCAPE) {
            showStatus("상태: 가로 화면으로 전환 중입니다.");
            return;
        }
        handleLaunchIntent(getIntent());
    }

    @Override
    protected void onNewIntent(Intent intent) {
        super.onNewIntent(intent);
        setIntent(intent);
        handleLaunchIntent(intent);
    }

    @Override
    protected void onDestroy() {
        if (receiverRegistered) {
            unregisterReceiver(accessoryReceiver);
            receiverRegistered = false;
        }
        permissionAccessory = null;
        permissionRequestPending = false;
        stopCurrentSession();
        avcDisplay.close();
        mainHandler.removeCallbacks(inputStatusUpdate);
        super.onDestroy();
    }

    private void createStatusView() {
        LinearLayout layout = new LinearLayout(this);
        layout.setOrientation(LinearLayout.VERTICAL);
        int padding = (int) (24 * getResources().getDisplayMetrics().density + 0.5f);
        layout.setPadding(padding, padding, padding, padding);

        TextView title = new TextView(this);
        title.setText("RP6 USB 액세서리 진단");
        title.setTextSize(22);
        layout.addView(title, new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT));

        statusView = new TextView(this);
        statusView.setTextSize(16);
        renderStatus();
        LinearLayout.LayoutParams statusParams = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT);
        statusParams.topMargin = padding / 2;
        layout.addView(statusView, statusParams);
        statusLayout = layout;

        imageView = new ImageView(this);
        imageView.setScaleType(ImageView.ScaleType.FIT_CENTER);
        imageView.setBackgroundColor(0xff000000);
        imageView.setContentDescription("USB JPEG diagnostic image");
        imageView.setLayoutParams(new ViewGroup.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT));
        surfaceView = new SurfaceView(this);
        surfaceView.setOnTouchListener((v, e) -> {
            synchronized (inputStateLock) {
                int action = e.getActionMasked();
                if (action == MotionEvent.ACTION_DOWN) finger = e.getPointerId(0);
                int i = e.findPointerIndex(finger);
                if (i >= 0) {
                    touchX = Math.max(0, Math.min(1279, (int)(1280 * e.getX(i) / v.getWidth())));
                    touchY = Math.max(0, Math.min(719, (int)(720 * e.getY(i) / v.getHeight())));
                }
                if (action == MotionEvent.ACTION_CANCEL || action == MotionEvent.ACTION_UP ||
                        (action == MotionEvent.ACTION_POINTER_UP && i == e.getActionIndex())) finger = -1;
            }
            return true;
        });
        surfaceView.getHolder().addCallback(new SurfaceHolder.Callback() {
            @Override
            public void surfaceCreated(SurfaceHolder holder) {
                avcDisplay.setSurface(holder.getSurface());
            }

            @Override
            public void surfaceChanged(SurfaceHolder holder, int format, int width, int height) {
                avcDisplay.setSurface(holder.getSurface());
            }

            @Override
            public void surfaceDestroyed(SurfaceHolder holder) {
                avcDisplay.setSurface(null);
            }
        });
        setContentView(layout);
    }

    @Override
    public boolean dispatchKeyEvent(KeyEvent event) {
        int button = keyButtonMask(event.getKeyCode());
        int action = event.getAction();
        if (button != 0 && isControllerKeySource(event.getSource())
                && (action == KeyEvent.ACTION_DOWN || action == KeyEvent.ACTION_UP)) {
            synchronized (inputStateLock) {
                if (action == KeyEvent.ACTION_DOWN) {
                    keyButtons |= button;
                } else {
                    keyButtons &= ~button;
                }
            }
            scheduleInputStatusUpdate();
            return true;
        }
        return super.dispatchKeyEvent(event);
    }

    @Override
    public boolean dispatchGenericMotionEvent(MotionEvent event) {
        if ((event.getSource() & InputDevice.SOURCE_JOYSTICK) != InputDevice.SOURCE_JOYSTICK
                || event.getAction() != MotionEvent.ACTION_MOVE) {
            return super.dispatchGenericMotionEvent(event);
        }
        synchronized (inputStateLock) {
            hatX = event.getAxisValue(MotionEvent.AXIS_HAT_X);
            hatY = event.getAxisValue(MotionEvent.AXIS_HAT_Y);
            stickX = event.getAxisValue(MotionEvent.AXIS_X);
            stickY = event.getAxisValue(MotionEvent.AXIS_Y);
            stickZ = event.getAxisValue(MotionEvent.AXIS_Z);
            stickRz = event.getAxisValue(MotionEvent.AXIS_RZ);
            triggerBrake = event.getAxisValue(MotionEvent.AXIS_BRAKE);
            triggerGas = event.getAxisValue(MotionEvent.AXIS_GAS);
        }
        scheduleInputStatusUpdate();
        return true;
    }

    @Override
    public void onWindowFocusChanged(boolean hasFocus) {
        super.onWindowFocusChanged(hasFocus);
        if (!hasFocus) {
            clearInputState();
        }
    }

    private static boolean isControllerKeySource(int source) {
        return (source & InputDevice.SOURCE_GAMEPAD) == InputDevice.SOURCE_GAMEPAD
                || (source & InputDevice.SOURCE_DPAD) == InputDevice.SOURCE_DPAD;
    }

    private static int keyButtonMask(int keyCode) {
        switch (keyCode) {
            case KeyEvent.KEYCODE_BUTTON_A:
                return BUTTON_A;
            case KeyEvent.KEYCODE_BUTTON_B:
                return BUTTON_B;
            case KeyEvent.KEYCODE_BUTTON_X:
                return BUTTON_X;
            case KeyEvent.KEYCODE_BUTTON_Y:
                return BUTTON_Y;
            case KeyEvent.KEYCODE_BUTTON_L1:
                return BUTTON_L1;
            case KeyEvent.KEYCODE_BUTTON_R1:
                return BUTTON_R1;
            case KeyEvent.KEYCODE_BUTTON_THUMBL:
                return BUTTON_L3;
            case KeyEvent.KEYCODE_BUTTON_THUMBR:
                return BUTTON_R3;
            case KeyEvent.KEYCODE_BUTTON_START:
                return BUTTON_START;
            case KeyEvent.KEYCODE_BUTTON_SELECT:
                return BUTTON_SELECT;
            case KeyEvent.KEYCODE_DPAD_UP:
                return BUTTON_DPAD_UP;
            case KeyEvent.KEYCODE_DPAD_DOWN:
                return BUTTON_DPAD_DOWN;
            case KeyEvent.KEYCODE_DPAD_LEFT:
                return BUTTON_DPAD_LEFT;
            case KeyEvent.KEYCODE_DPAD_RIGHT:
                return BUTTON_DPAD_RIGHT;
            default:
                return 0;
        }
    }

    private void scheduleInputStatusUpdate() {
        synchronized (inputStatusLock) {
            if (inputStatusUpdatePending) {
                return;
            }
            long elapsed = SystemClock.uptimeMillis() - lastInputStatusUpdate;
            long delay = Math.max(0, INPUT_STATUS_INTERVAL_MS - elapsed);
            inputStatusUpdatePending = true;
            mainHandler.postDelayed(inputStatusUpdate, delay);
        }
    }

    private void clearInputState() {
        synchronized (inputStateLock) {
            keyButtons = 0;
            hatX = 0;
            hatY = 0;
            stickX = 0;
            stickY = 0;
            stickZ = 0;
            stickRz = 0;
            triggerBrake = 0;
            triggerGas = 0;
        }
        scheduleInputStatusUpdate();
    }

    private void renderStatus() {
        if (statusView != null) {
            statusView.setText(connectionStatus + "\n" + makeInputStatus());
        }
    }

    private String makeInputStatus() {
        synchronized (inputStateLock) {
            int buttons = currentButtonsUnsafe();
            StringBuilder pressed = new StringBuilder();
            appendButton(pressed, buttons, BUTTON_A, "A");
            appendButton(pressed, buttons, BUTTON_B, "B");
            appendButton(pressed, buttons, BUTTON_X, "X");
            appendButton(pressed, buttons, BUTTON_Y, "Y");
            appendButton(pressed, buttons, BUTTON_L1, "L1");
            appendButton(pressed, buttons, BUTTON_R1, "R1");
            appendButton(pressed, buttons, BUTTON_L3, "L3");
            appendButton(pressed, buttons, BUTTON_R3, "R3");
            appendButton(pressed, buttons, BUTTON_START, "시작");
            appendButton(pressed, buttons, BUTTON_SELECT, "선택");
            appendButton(pressed, buttons, BUTTON_DPAD_UP, "↑");
            appendButton(pressed, buttons, BUTTON_DPAD_DOWN, "↓");
            appendButton(pressed, buttons, BUTTON_DPAD_LEFT, "←");
            appendButton(pressed, buttons, BUTTON_DPAD_RIGHT, "→");
            if (pressed.length() == 0) {
                pressed.append("-");
            }
            return String.format(Locale.US, "패드: %s | L%d,%d R%d,%d LT%d RT%d",
                    pressed,
                    axisPercent(stickX), axisPercent(-stickY),
                    axisPercent(stickZ), axisPercent(-stickRz),
                    triggerPercent(triggerBrake), triggerPercent(triggerGas));
        }
    }

    private static void appendButton(StringBuilder output, int buttons, int mask, String label) {
        if ((buttons & mask) != 0) {
            if (output.length() != 0) {
                output.append(' ');
            }
            output.append(label);
        }
    }

    private static int axisPercent(float value) {
        return Math.round(clampAxis(value) * 100);
    }

    private static int triggerPercent(float value) {
        return Math.round(clampTrigger(value) * 100);
    }

    private static float clampAxis(float value) {
        if (Float.isNaN(value)) {
            return 0;
        }
        return Math.max(-1, Math.min(1, value));
    }

    private static float clampTrigger(float value) {
        if (Float.isNaN(value)) {
            return 0;
        }
        return Math.max(0, Math.min(1, value));
    }

    private void registerAccessoryReceiver() {
        IntentFilter filter = new IntentFilter();
        filter.addAction(ACTION_USB_PERMISSION);
        filter.addAction(UsbManager.ACTION_USB_ACCESSORY_DETACHED);
        if (Build.VERSION.SDK_INT >= 33) {
            registerReceiver(accessoryReceiver, filter, Context.RECEIVER_NOT_EXPORTED);
        } else {
            registerReceiver(accessoryReceiver, filter);
        }
        receiverRegistered = true;
    }

    private void handleLaunchIntent(Intent intent) {
        UsbAccessory accessory = intent == null ? null : accessoryFrom(intent);
        if (accessory == null) {
            accessory = findSupportedAccessory();
        }
        if (accessory == null) {
            showStatus("상태: RP6Lab / ScreenPadProbe / 1 액세서리를 연결하세요.");
        } else {
            connectToAccessory(accessory);
        }
    }

    private UsbAccessory findSupportedAccessory() {
        if (usbManager == null) {
            return null;
        }
        UsbAccessory[] accessories = usbManager.getAccessoryList();
        if (accessories == null) {
            return null;
        }
        for (UsbAccessory accessory : accessories) {
            if (isSupportedAccessory(accessory)) {
                return accessory;
            }
        }
        return null;
    }

    private boolean isSupportedAccessory(UsbAccessory accessory) {
        return accessory != null
                && "RP6Lab".equals(accessory.getManufacturer())
                && "ScreenPadProbe".equals(accessory.getModel())
                && "1".equals(accessory.getVersion());
    }

    private void connectToAccessory(UsbAccessory accessory) {
        if (!isSupportedAccessory(accessory)) {
            showStatus("상태: 지원하지 않는 USB 액세서리입니다.");
            return;
        }
        if (activeDescriptor != null && accessory.equals(activeAccessory)) {
            return;
        }
        if (activeDescriptor != null) {
            stopCurrentSession();
        }
        try {
            if (usbManager.hasPermission(accessory)) {
                openAccessory(accessory);
            } else {
                requestAccessoryPermission(accessory);
            }
        } catch (RuntimeException exception) {
            permissionAccessory = null;
            permissionRequestPending = false;
            showStatus("상태: USB 권한 또는 연결 확인 실패 (" + exception.getClass().getSimpleName() + ").");
        }
    }

    private void requestAccessoryPermission(UsbAccessory accessory) {
        if (permissionRequestPending && accessory.equals(permissionAccessory)) {
            return;
        }
        permissionAccessory = accessory;
        permissionRequestPending = true;
        showStatus("상태: USB 액세서리 권한을 요청했습니다. 기기에서 허용하세요.");

        Intent permissionIntent = new Intent(ACTION_USB_PERMISSION)
                .setPackage(getPackageName());
        int flags = Build.VERSION.SDK_INT >= Build.VERSION_CODES.S
                ? PendingIntent.FLAG_MUTABLE : 0;
        PendingIntent pendingIntent = PendingIntent.getBroadcast(
                this, 1, permissionIntent, flags);
        usbManager.requestPermission(accessory, pendingIntent);
    }

    private void handlePermissionResult(Intent intent) {
        UsbAccessory accessory = accessoryFrom(intent);
        if (accessory == null || !permissionRequestPending
                || permissionAccessory == null || !permissionAccessory.equals(accessory)) {
            return;
        }
        permissionAccessory = null;
        permissionRequestPending = false;
        if (intent.getBooleanExtra(UsbManager.EXTRA_PERMISSION_GRANTED, false)) {
            openAccessory(accessory);
        } else {
            showStatus("상태: USB 액세서리 권한이 거부되었습니다. 다시 연결하거나 앱을 여세요.");
        }
    }

    private void openAccessory(UsbAccessory accessory) {
        ParcelFileDescriptor descriptor;
        try {
            descriptor = usbManager.openAccessory(accessory);
        } catch (RuntimeException exception) {
            showStatus("상태: USB 액세서리를 열지 못했습니다. 다시 연결하세요.");
            return;
        }
        if (descriptor == null) {
            showStatus("상태: USB 액세서리를 열지 못했습니다. 다시 연결하세요.");
            return;
        }

        activeAccessory = accessory;
        activeDescriptor = descriptor;
        clearInputState();
        avcDisplay.clearInput();
        long currentSession = ++sessionId;
        showStatus("상태: 연결됨. PING/POLL 37바이트 프레임 대기 중입니다.");
        Thread worker = new Thread(
                () -> runEchoLoop(descriptor, currentSession), "rp6-accessory-echo");
        ioThread = worker;
        try {
            worker.start();
        } catch (RuntimeException exception) {
            stopCurrentSession();
            showStatus("상태: USB 통신 작업을 시작하지 못했습니다.");
        }
    }

    private void runEchoLoop(ParcelFileDescriptor descriptor, long currentSession) {
        String endStatus = "상태: USB 연결이 종료되었습니다.";
        long echoedFrames = 0;
        long polledFrames = 0;
        long displayedImages = 0;
        long lastProgressStatus = 0;
        boolean progressStatusPosted = false;
        try {
            FileDescriptor fileDescriptor = descriptor.getFileDescriptor();
            InputStream input = new FileInputStream(fileDescriptor);
            OutputStream output = new FileOutputStream(fileDescriptor);
            byte[] readBuffer = new byte[READ_BUFFER_SIZE];
            byte[] frame = new byte[FRAME_LENGTH];
            int frameSize = 0;
            byte[] imageHeader = null;
            byte[] imagePayload = null;
            int imagePayloadSize = 0;
            int bytesRead;
            while ((bytesRead = input.read(readBuffer)) != -1) {
                for (int i = 0; i < bytesRead; i++) {
                    if (imagePayload != null) {
                        int copyLength = Math.min(bytesRead - i,
                                imagePayload.length - imagePayloadSize);
                        System.arraycopy(readBuffer, i, imagePayload, imagePayloadSize, copyLength);
                        imagePayloadSize += copyLength;
                        i += copyLength - 1;
                        if (imagePayloadSize == imagePayload.length) {
                            if (imageHeader[0] == 'J') {
                                Bitmap bitmap = decodeJpeg(imagePayload);
                                if (bitmap == null) {
                                    postSessionStatus(currentSession,
                                            "상태: JPEG 디코딩 실패 또는 이미지 크기 초과.");
                                } else if (displayImageAndWait(bitmap, currentSession)
                                        && currentSession == sessionId) {
                                    output.write(makeImagePadFrame(imageHeader));
                                    output.flush();
                                    displayedImages++;
                                    long now = SystemClock.uptimeMillis();
                                    if (!progressStatusPosted || now - lastProgressStatus >= 1000) {
                                        postSessionStatus(currentSession,
                                                "상태: JPEG " + displayedImages + "회 표시.");
                                        lastProgressStatus = now;
                                        progressStatusPosted = true;
                                    }
                                }
                            } else if (currentSession == sessionId
                                    && isAnnexBAccessUnit(imagePayload)
                                    && avcDisplay.enqueue(imagePayload)) {
                                showAvcStream(currentSession);
                                output.write(makeImagePadFrame(imageHeader));
                                output.flush();
                                displayedImages++;
                                long now = SystemClock.uptimeMillis();
                                if (!progressStatusPosted || now - lastProgressStatus >= 1000) {
                                    postSessionStatus(currentSession,
                                            "상태: AVC " + displayedImages + "회 입력 대기열 전송.");
                                    lastProgressStatus = now;
                                    progressStatusPosted = true;
                                }
                            } else if (imageHeader[0] == 'A') {
                                postSessionStatus(currentSession,
                                        "상태: AVC access unit 형식 또는 크기가 올바르지 않습니다.");
                            }
                            imageHeader = null;
                            imagePayload = null;
                            imagePayloadSize = 0;
                        }
                    } else {
                        frame[frameSize++] = readBuffer[i];
                        if (frameSize == FRAME_LENGTH) {
                            int payloadLength = jpegPayloadLength(frame);
                            if (payloadLength <= 0) {
                                payloadLength = avcPayloadLength(frame);
                            }
                            if (payloadLength > 0) {
                                imageHeader = frame.clone();
                                imagePayload = new byte[payloadLength];
                                imagePayloadSize = 0;
                            } else if (isPingFrame(frame)) {
                                byte[] reply = makePongFrame(frame);
                                output.write(reply);
                                output.flush();
                                echoedFrames++;
                                long now = SystemClock.uptimeMillis();
                                if (!progressStatusPosted || now - lastProgressStatus >= 1000) {
                                    postSessionStatus(currentSession,
                                            "상태: 연결됨. PONG " + echoedFrames + "회 전송.");
                                    lastProgressStatus = now;
                                    progressStatusPosted = true;
                                }
                            } else if (isPollFrame(frame)) {
                                keepAvcStreamAlive(currentSession);
                                byte[] reply = makePadFrame(frame);
                                output.write(reply);
                                output.flush();
                                polledFrames++;
                                long now = SystemClock.uptimeMillis();
                                if (!progressStatusPosted || now - lastProgressStatus >= 1000) {
                                    postSessionStatus(currentSession,
                                            "상태: 연결됨. PAD 응답 " + polledFrames + "회 전송.");
                                    lastProgressStatus = now;
                                    progressStatusPosted = true;
                                }
                            } else {
                                long now = SystemClock.uptimeMillis();
                                if (!progressStatusPosted || now - lastProgressStatus >= 1000) {
                                    postSessionStatus(currentSession,
                                            "상태: 잘못된 프레임(PING/POLL/JPG1/AVC1 형식 확인 필요).");
                                    lastProgressStatus = now;
                                    progressStatusPosted = true;
                                }
                            }
                            frameSize = 0;
                        }
                    }
                }
            }
        } catch (IOException exception) {
            endStatus = "상태: USB 연결이 끊겼거나 읽기/쓰기에 실패했습니다.";
        } finally {
            try {
                descriptor.close();
            } catch (IOException ignored) {
                // Already detached or closed by the activity.
            }
            String finalStatus = endStatus;
            runOnUiThread(() -> finishSession(currentSession, finalStatus));
        }
    }

    private static boolean isPingFrame(byte[] frame) {
        if (frame[0] != 'P' || frame[1] != 'I' || frame[2] != 'N'
                || frame[3] != 'G' || frame[4] != ':') {
            return false;
        }
        for (int i = 5; i < FRAME_LENGTH; i++) {
            byte value = frame[i];
            if (!((value >= '0' && value <= '9') || (value >= 'a' && value <= 'f'))) {
                return false;
            }
        }
        return true;
    }

    private static int jpegPayloadLength(byte[] header) {
        if (header[0] != 'J' || header[1] != 'P' || header[2] != 'G'
                || header[3] != '1' || header[4] != ':') {
            return -1;
        }
        long length = 0;
        for (int i = 5; i < 13; i++) {
            int digit = hexDigit(header[i], true);
            if (digit < 0) {
                return -1;
            }
            length = (length << 4) | digit;
        }
        if (length <= 0 || length > MAX_JPEG_LENGTH) {
            return -1;
        }
        for (int i = 13; i < FRAME_LENGTH; i++) {
            if (hexDigit(header[i], false) < 0) {
                return -1;
            }
        }
        return (int) length;
    }

    private static int avcPayloadLength(byte[] header) {
        if (header[0] != 'A' || header[1] != 'V' || header[2] != 'C'
                || header[3] != '1' || header[4] != ':') {
            return -1;
        }
        long length = 0;
        for (int i = 5; i < 13; i++) {
            int digit = hexDigit(header[i], true);
            if (digit < 0) {
                return -1;
            }
            length = (length << 4) | digit;
        }
        if (length <= 0 || length > MAX_AVC_LENGTH) {
            return -1;
        }
        for (int i = 13; i < FRAME_LENGTH; i++) {
            if (hexDigit(header[i], false) < 0) {
                return -1;
            }
        }
        return (int) length;
    }

    private static boolean isAnnexBAccessUnit(byte[] accessUnit) {
        for (int i = 0; i + 3 < accessUnit.length; i++) {
            if (accessUnit[i] != 0 || accessUnit[i + 1] != 0) {
                continue;
            }
            int nalHeaderOffset;
            if (accessUnit[i + 2] == 1) {
                nalHeaderOffset = i + 3;
            } else if (accessUnit[i + 2] == 0 && accessUnit[i + 3] == 1) {
                nalHeaderOffset = i + 4;
            } else {
                continue;
            }
            return nalHeaderOffset < accessUnit.length
                    && (accessUnit[nalHeaderOffset] & 0x1f) == 9;
        }
        return false;
    }

    private static int hexDigit(byte value, boolean allowUppercase) {
        if (value >= '0' && value <= '9') {
            return value - '0';
        }
        if (value >= 'a' && value <= 'f') {
            return value - 'a' + 10;
        }
        if (allowUppercase && value >= 'A' && value <= 'F') {
            return value - 'A' + 10;
        }
        return -1;
    }

    private static Bitmap decodeJpeg(byte[] jpeg) {
        if (jpeg.length < 4 || (jpeg[0] & 0xff) != 0xff || (jpeg[1] & 0xff) != 0xd8) {
            return null;
        }
        BitmapFactory.Options bounds = new BitmapFactory.Options();
        bounds.inJustDecodeBounds = true;
        BitmapFactory.decodeByteArray(jpeg, 0, jpeg.length, bounds);
        if (!"image/jpeg".equals(bounds.outMimeType)
                || bounds.outWidth <= 0 || bounds.outWidth > MAX_JPEG_WIDTH
                || bounds.outHeight <= 0 || bounds.outHeight > MAX_JPEG_HEIGHT) {
            return null;
        }
        Bitmap bitmap = BitmapFactory.decodeByteArray(jpeg, 0, jpeg.length, null);
        if (bitmap == null || bitmap.getWidth() > MAX_JPEG_WIDTH
                || bitmap.getHeight() > MAX_JPEG_HEIGHT) {
            if (bitmap != null) {
                bitmap.recycle();
            }
            return null;
        }
        return bitmap;
    }

    private boolean displayImageAndWait(Bitmap bitmap, long currentSession) {
        CountDownLatch assigned = new CountDownLatch(1);
        Object assignmentLock = new Object();
        boolean[] displayed = new boolean[1];
        boolean[] expired = new boolean[1];
        if (!mainHandler.post(() -> {
            try {
                synchronized (assignmentLock) {
                    if (expired[0] || currentSession != sessionId
                            || isFinishing() || isDestroyed()) {
                        return;
                    }
                    imageView.setImageBitmap(bitmap);
                    if (!imageStreaming) {
                        getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
                        enterImmersiveMode();
                        imageStreaming = true;
                    }
                    if (showingAvcSurface) {
                        setContentView(imageView);
                        showingAvcSurface = false;
                    }
                    scheduleVideoStreamTimeout();
                    displayed[0] = true;
                }
            } finally {
                assigned.countDown();
            }
        })) {
            return false;
        }
        try {
            if (!assigned.await(IMAGE_ASSIGNMENT_TIMEOUT_MS, TimeUnit.MILLISECONDS)) {
                synchronized (assignmentLock) {
                    expired[0] = true;
                }
                return false;
            }
            return displayed[0];
        } catch (InterruptedException exception) {
            synchronized (assignmentLock) {
                expired[0] = true;
            }
            Thread.currentThread().interrupt();
            return false;
        }
    }

    private void showAvcStream(long currentSession) {
        mainHandler.post(() -> {
            if (currentSession != sessionId || isFinishing() || isDestroyed()) {
                return;
            }
            if (!imageStreaming) {
                getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
                enterImmersiveMode();
                imageStreaming = true;
            }
            if (!showingAvcSurface) {
                setContentView(surfaceView);
                showingAvcSurface = true;
            }
            scheduleVideoStreamTimeout();
        });
    }

    private void keepAvcStreamAlive(long currentSession) {
        mainHandler.post(() -> {
            if (currentSession == sessionId && imageStreaming && showingAvcSurface) {
                scheduleVideoStreamTimeout();
            }
        });
    }

    private void scheduleVideoStreamTimeout() {
        mainHandler.removeCallbacks(streamTimeout);
        mainHandler.postDelayed(streamTimeout, VIDEO_STREAM_TIMEOUT_MS);
    }

    @SuppressWarnings("deprecation")
    private void enterImmersiveMode() {
        if (Build.VERSION.SDK_INT >= 30 && getWindow().getInsetsController() != null) {
            getWindow().getInsetsController().hide(android.view.WindowInsets.Type.systemBars());
        } else {
            getWindow().getDecorView().setSystemUiVisibility(
                    android.view.View.SYSTEM_UI_FLAG_FULLSCREEN
                            | android.view.View.SYSTEM_UI_FLAG_HIDE_NAVIGATION
                            | android.view.View.SYSTEM_UI_FLAG_IMMERSIVE_STICKY);
        }
    }

    @SuppressWarnings("deprecation")
    private void leaveImmersiveMode() {
        if (Build.VERSION.SDK_INT >= 30 && getWindow().getInsetsController() != null) {
            getWindow().getInsetsController().show(android.view.WindowInsets.Type.systemBars());
        } else {
            getWindow().getDecorView().setSystemUiVisibility(android.view.View.SYSTEM_UI_FLAG_VISIBLE);
        }
    }

    private static byte[] makePongFrame(byte[] ping) {
        byte[] pong = new byte[FRAME_LENGTH];
        byte[] prefix = "PONG:".getBytes(StandardCharsets.US_ASCII);
        System.arraycopy(prefix, 0, pong, 0, prefix.length);
        System.arraycopy(ping, 5, pong, 5, FRAME_LENGTH - 5);
        return pong;
    }

    private static boolean isPollFrame(byte[] frame) {
        if (frame[0] != 'P' || frame[1] != 'O' || frame[2] != 'L'
                || frame[3] != 'L' || frame[4] != ':') {
            return false;
        }
        for (int i = 5; i < FRAME_LENGTH; i++) {
            byte value = frame[i];
            if (!((value >= '0' && value <= '9') || (value >= 'a' && value <= 'f'))) {
                return false;
            }
        }
        return true;
    }

    private byte[] makePadFrame(byte[] poll) {
        return makePadFrame(poll, 5);
    }

    private byte[] makeImagePadFrame(byte[] header) {
        return makePadFrame(header, 13);
    }

    private byte[] makePadFrame(byte[] tokenFrame, int tokenOffset) {
        byte[] reply = new byte[FRAME_LENGTH + 5];
        byte[] prefix = "PAD1:".getBytes(StandardCharsets.US_ASCII);
        System.arraycopy(prefix, 0, reply, 0, prefix.length);
        System.arraycopy(tokenFrame, tokenOffset, reply, 5, 20);

        synchronized (inputStateLock) {
            int buttons = currentButtonsUnsafe();
            writeShortLittleEndian(reply, 25, (short) buttons);
            reply[27] = (byte) Math.round(clampTrigger(triggerBrake) * 255);
            reply[28] = (byte) Math.round(clampTrigger(triggerGas) * 255);
            writeShortLittleEndian(reply, 29, axisToShort(stickX));
            writeShortLittleEndian(reply, 31, axisToShort(-stickY));
            writeShortLittleEndian(reply, 33, axisToShort(stickZ));
            writeShortLittleEndian(reply, 35, axisToShort(-stickRz));
            reply[37] = (byte)(finger >= 0 ? 1 : 0);
            writeShortLittleEndian(reply, 38, (short)touchX);
            writeShortLittleEndian(reply, 40, (short)touchY);
        }
        return reply;
    }

    private int currentButtonsUnsafe() {
        int buttons = keyButtons;
        if (hatY <= -0.5f) {
            buttons |= BUTTON_DPAD_UP;
        } else if (hatY >= 0.5f) {
            buttons |= BUTTON_DPAD_DOWN;
        }
        if (hatX <= -0.5f) {
            buttons |= BUTTON_DPAD_LEFT;
        } else if (hatX >= 0.5f) {
            buttons |= BUTTON_DPAD_RIGHT;
        }
        return buttons;
    }

    private static short axisToShort(float value) {
        float clamped = clampAxis(value);
        if (clamped <= -1) {
            return Short.MIN_VALUE;
        }
        float scale = clamped < 0 ? 32768 : Short.MAX_VALUE;
        return (short) Math.round(clamped * scale);
    }

    private static void writeShortLittleEndian(byte[] output, int offset, short value) {
        output[offset] = (byte) (value & 0xff);
        output[offset + 1] = (byte) ((value >>> 8) & 0xff);
    }

    private void postSessionStatus(long currentSession, String status) {
        runOnUiThread(() -> {
            if (currentSession == sessionId && statusView != null) {
                showStatus(status);
            }
        });
    }

    private void finishSession(long finishedSession, String status) {
        if (finishedSession != sessionId) {
            return;
        }
        activeAccessory = null;
        activeDescriptor = null;
        ioThread = null;
        clearInputState();
        restoreStatusScreen();
        showStatus(status);
    }

    private void handleDetach(UsbAccessory accessory) {
        if (accessory == null) {
            return;
        }
        if (permissionAccessory != null && permissionAccessory.equals(accessory)) {
            permissionAccessory = null;
            permissionRequestPending = false;
        }
        if (activeAccessory != null && activeAccessory.equals(accessory)) {
            stopCurrentSession();
            restoreStatusScreen();
            showStatus("상태: USB 액세서리가 분리되었습니다.");
        }
    }

    private void stopCurrentSession() {
        sessionId++;
        ParcelFileDescriptor descriptor = activeDescriptor;
        activeDescriptor = null;
        activeAccessory = null;
        ioThread = null;
        clearInputState();
        avcDisplay.clearInput();
        restoreStatusScreen();
        if (descriptor != null) {
            try {
                descriptor.close();
            } catch (IOException ignored) {
                // The I/O thread may already have closed it.
            }
        }
    }

    @SuppressWarnings("deprecation")
    private UsbAccessory accessoryFrom(Intent intent) {
        if (intent == null) {
            return null;
        }
        if (Build.VERSION.SDK_INT >= 33) {
            return intent.getParcelableExtra(UsbManager.EXTRA_ACCESSORY, UsbAccessory.class);
        }
        return intent.getParcelableExtra(UsbManager.EXTRA_ACCESSORY);
    }

    private void showStatus(String status) {
        connectionStatus = status;
        renderStatus();
    }

    private void restoreStatusScreen() {
        if (!imageStreaming) {
            return;
        }
        imageStreaming = false;
        showingAvcSurface = false;
        avcDisplay.clearInput();
        avcDisplay.setSurface(null);
        if (imageView != null) {
            imageView.setImageDrawable(null);
        }
        mainHandler.removeCallbacks(streamTimeout);
        getWindow().clearFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
        leaveImmersiveMode();
        if (statusLayout != null) {
            setContentView(statusLayout);
        }
    }

    private final class AvcDisplay implements Runnable {
        private static final int INPUT_QUEUE_CAPACITY = 2;
        private static final String TAG = "RP6AVC";

        private final ArrayBlockingQueue<byte[]> inputQueue =
                new ArrayBlockingQueue<>(INPUT_QUEUE_CAPACITY);
        private volatile Surface requestedSurface;
        private volatile boolean running;
        private volatile boolean closed;
        private volatile Thread worker;

        boolean enqueue(byte[] accessUnit) {
            if (closed || !isAnnexBAccessUnit(accessUnit)) {
                return false;
            }
            // Reference pictures cannot be discarded like independent JPEGs.
            try {
                if (!inputQueue.offer(accessUnit, 750, TimeUnit.MILLISECONDS)) {
                    Log.e(TAG, "Decoder input stalled");
                    return false;
                }
            } catch (InterruptedException interrupted) {
                Thread.currentThread().interrupt();
                return false;
            }
            Thread currentWorker = worker;
            if (currentWorker != null) {
                currentWorker.interrupt();
            }
            return true;
        }

        void clearInput() {
            inputQueue.clear();
        }

        synchronized void setSurface(Surface surface) {
            if (closed) {
                return;
            }
            requestedSurface = surface != null && surface.isValid() ? surface : null;
            if (requestedSurface == null) {
                inputQueue.clear();
            } else if (worker == null || !worker.isAlive()) {
                running = true;
                worker = new Thread(this, "rp6-avc-decoder");
                worker.start();
            }
            Thread currentWorker = worker;
            if (currentWorker != null) {
                currentWorker.interrupt();
            }
        }

        synchronized void close() {
            closed = true;
            running = false;
            requestedSurface = null;
            inputQueue.clear();
            if (worker != null) {
                worker.interrupt();
            }
        }

        @Override
        public void run() {
            MediaCodec codec = null;
            HandlerThread renderThread = null;
            Surface configuredSurface = null;
            byte[] pendingAccessUnit = null;
            MediaCodec.BufferInfo outputInfo = new MediaCodec.BufferInfo();
            while (running) {
                Surface targetSurface = requestedSurface;
                if (codec != null && targetSurface != configuredSurface) {
                    releaseCodec(codec);
                    codec = null;
                    configuredSurface = null;
                    stopRenderThread(renderThread);
                    renderThread = null;
                    pendingAccessUnit = null;
                }
                if (targetSurface == null || !targetSurface.isValid()) {
                    sleepWorker(10);
                    continue;
                }
                if (codec == null) {
                    try {
                        MediaFormat format = MediaFormat.createVideoFormat(
                                MediaFormat.MIMETYPE_VIDEO_AVC, 1280, 720);
                        format.setInteger(MediaFormat.KEY_FRAME_RATE, 60);
                        format.setInteger(MediaFormat.KEY_MAX_INPUT_SIZE, MAX_AVC_LENGTH);
                        if (Build.VERSION.SDK_INT >= 23) {
                            format.setInteger(MediaFormat.KEY_OPERATING_RATE, 60);
                        }
                        if (Build.VERSION.SDK_INT >= 30) {
                            format.setInteger(MediaFormat.KEY_LOW_LATENCY, 1);
                        }
                        String decoderName = new MediaCodecList(MediaCodecList.REGULAR_CODECS)
                                .findDecoderForFormat(format);
                        if (decoderName == null) {
                            throw new IllegalStateException("No AVC decoder supports 1280x720");
                        }
                        codec = MediaCodec.createByCodecName(decoderName);
                        codec.configure(format, targetSurface, null, 0);
                        codec.start();
                        configuredSurface = targetSurface;
                        if (Build.VERSION.SDK_INT >= 23) {
                            renderThread = new HandlerThread("rp6-avc-rendered");
                            renderThread.start();
                            installRenderedFrameLogger(codec, decoderName,
                                    new Handler(renderThread.getLooper()));
                        }
                        Log.i(TAG, "decoder=" + decoderName + " configured 1280x720@60");
                    } catch (IOException | RuntimeException exception) {
                        Log.e(TAG, "AVC decoder setup failed", exception);
                        releaseCodec(codec);
                        codec = null;
                        configuredSurface = null;
                        stopRenderThread(renderThread);
                        renderThread = null;
                        sleepWorker(500);
                        continue;
                    }
                }

                boolean didWork = false;
                try {
                    int outputIndex;
                    while ((outputIndex = codec.dequeueOutputBuffer(outputInfo, 0)) >= 0) {
                        codec.releaseOutputBuffer(outputIndex, true);
                        didWork = true;
                    }
                    if (pendingAccessUnit == null) {
                        pendingAccessUnit = inputQueue.poll();
                    }
                    if (pendingAccessUnit != null) {
                        int inputIndex = codec.dequeueInputBuffer(0);
                        if (inputIndex >= 0) {
                            ByteBuffer inputBuffer = codec.getInputBuffer(inputIndex);
                            if (inputBuffer == null
                                    || pendingAccessUnit.length > inputBuffer.remaining()) {
                                codec.queueInputBuffer(inputIndex, 0, 0,
                                        System.nanoTime() / 1000, 0);
                                Log.w(TAG, "Dropped AVC access unit larger than decoder input buffer");
                            } else {
                                inputBuffer.put(pendingAccessUnit);
                                codec.queueInputBuffer(inputIndex, 0, pendingAccessUnit.length,
                                        System.nanoTime() / 1000, 0);
                            }
                            pendingAccessUnit = null;
                            didWork = true;
                        }
                    }
                } catch (RuntimeException exception) {
                    Log.e(TAG, "AVC decoder processing failed; restarting", exception);
                    releaseCodec(codec);
                    codec = null;
                    configuredSurface = null;
                    stopRenderThread(renderThread);
                    renderThread = null;
                    pendingAccessUnit = null;
                    inputQueue.clear();
                    sleepWorker(250);
                    continue;
                }
                if (!didWork) {
                    sleepWorker(2);
                }
            }
            releaseCodec(codec);
            stopRenderThread(renderThread);
            synchronized (this) {
                if (worker == Thread.currentThread()) {
                    worker = null;
                }
            }
        }

        private void installRenderedFrameLogger(
                MediaCodec codec, String decoderName, Handler handler) {
            final long[] windowStartNanos = {System.nanoTime()};
            final long[] renderedFrames = {0};
            codec.setOnFrameRenderedListener((renderedCodec, presentationTimeUs, nanoTime) -> {
                renderedFrames[0]++;
                long elapsedNanos = nanoTime - windowStartNanos[0];
                if (elapsedNanos >= TimeUnit.SECONDS.toNanos(1)) {
                    double framesPerSecond = renderedFrames[0] * 1_000_000_000.0 / elapsedNanos;
                    Log.i(TAG, "decoder=" + decoderName + " renderedFps="
                            + String.format(Locale.US, "%.1f", framesPerSecond));
                    renderedFrames[0] = 0;
                    windowStartNanos[0] = nanoTime;
                }
            }, handler);
        }

        private void releaseCodec(MediaCodec codec) {
            if (codec == null) {
                return;
            }
            try {
                codec.stop();
            } catch (RuntimeException ignored) {
                // The codec may not have reached the started state.
            }
            try {
                codec.release();
            } catch (RuntimeException ignored) {
                // The codec may already have released its resources.
            }
        }

        private void stopRenderThread(HandlerThread thread) {
            if (thread != null) {
                thread.quitSafely();
            }
        }

        private void sleepWorker(long milliseconds) {
            try {
                Thread.sleep(milliseconds);
            } catch (InterruptedException ignored) {
                // Surface changes and new access units wake the polling loop.
            }
        }
    }
}
