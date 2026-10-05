mergeInto(LibraryManager.library, {
  LivayStudioEvent: function (ptr) {
    window.dispatchEvent(new CustomEvent("livay-runtime", {
      detail: JSON.parse(UTF8ToString(ptr))
    }));
  }
});
