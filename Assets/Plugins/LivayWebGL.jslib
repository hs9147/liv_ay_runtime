mergeInto(LibraryManager.library, {
  LivayRuntimeEvent: function (json) {
    window.dispatchEvent(new CustomEvent("livay-runtime", {
      detail: JSON.parse(UTF8ToString(json))
    }));
  }
});
