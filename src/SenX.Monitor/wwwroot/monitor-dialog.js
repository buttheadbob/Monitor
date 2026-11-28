// Opens and closes the browser's own dialog for ConfirmDialog. The component hands over its dialog and its Cancel button.

// Shows the dialog over the page, and gives the focus to Cancel, so Enter straight after it opens can't confirm a delete.
// False when this browser has no modal dialog, and the component shows it in the page instead.
export function open(dialog, cancel) {
    if (typeof dialog.showModal !== "function") {
        return false;
    }

    if (!dialog.open) {
        dialog.showModal();
    }

    cancel.focus();
    return true;
}

export function close(dialog) {
    if (typeof dialog.close === "function" && dialog.open) {
        dialog.close();
    }
}
