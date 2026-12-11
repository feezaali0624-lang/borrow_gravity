mergeInto(LibraryManager.library, {
  BorrowGravityQuit: function () {
    // Let the current Unity frame finish before asking the loader to tear it down.
    setTimeout(function () {
      window.dispatchEvent(new Event("borrow-gravity-quit"));
    }, 0);
  }
});
