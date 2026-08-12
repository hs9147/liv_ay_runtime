// Android native side of the Flutter↔Unity bridge (결정 26).
//
// GameBridge.cs calls:
//   new AndroidJavaClass("com.livay.runtime.UnityBridge").CallStatic("onEvent", json)
//
// The Flutter host app registers a callback before Unity starts:
//   UnityBridge.setEventCallback(json -> { /* forward to Dart */ });
//
// In practice the Flutter side uses a MethodChannel or EventChannel;
// this class is the glue that Unity JNI can reach without depending on
// the Flutter engine JAR.

package com.livay.runtime;

public class UnityBridge {
    public interface EventCallback {
        void onEvent(String json);
    }

    private static EventCallback _callback;

    // Called by Flutter host before Unity loads.
    public static void setEventCallback(EventCallback cb) {
        _callback = cb;
    }

    // Called by Unity C# via AndroidJavaClass.CallStatic.
    public static void onEvent(String json) {
        if (_callback != null) {
            _callback.onEvent(json);
        }
    }
}
