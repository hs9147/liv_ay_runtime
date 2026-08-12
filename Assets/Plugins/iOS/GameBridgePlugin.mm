// iOS native side of the Flutter↔Unity bridge (결정 26).
//
// Unity calls _SendEvent(json) → this forwards to the Flutter UnityBridge
// via a registered callback.  The Flutter host app must call
// GameBridgePlugin_setEventCallback before Unity loads.
//
// Flutter host app (Dart/native) wires this up via:
//   GameBridgePlugin_setEventCallback(^(const char* json) { ... });

#import <Foundation/Foundation.h>

typedef void (*EventCallback)(const char* json);

static EventCallback _callback = NULL;

// Called by Flutter native (Swift/ObjC) before Unity starts.
extern "C" void GameBridgePlugin_setEventCallback(EventCallback cb) {
    _callback = cb;
}

// Called by Unity C# via DllImport("__Internal").
extern "C" void _SendEvent(const char* json) {
    if (_callback) {
        _callback(json);
    }
}
