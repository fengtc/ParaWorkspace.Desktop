const chatScrollState = new WeakMap();
let lastReplyFileLink;

document.addEventListener("click", event => {
    document.querySelectorAll(".agent-picker[open]").forEach(picker => {
        if (!picker.contains(event.target)) picker.removeAttribute("open");
    });
});

window.paraWorkspaceBindReplyLinks = (pane, callback) => {
    const openFile = event => {
        const anchor = event.target.closest(".from-agent .message-body a[href]");
        const href = anchor?.getAttribute("href")?.trim();
        if (!href || /^(?:https?:|mailto:|\/\/|#)/i.test(href)) return;
        if (event.type === "auxclick" && event.button !== 1) return;

        event.preventDefault();
        lastReplyFileLink = anchor;
        callback.invokeMethodAsync("OpenReplyFile", href);
    };
    pane.addEventListener("click", openFile);
    pane.addEventListener("auxclick", openFile);
};

window.paraWorkspaceFocusReplyLink = () => {
    lastReplyFileLink?.focus({ preventScroll: true });
    lastReplyFileLink = undefined;
};

window.paraWorkspacePositionFileLine = pane => {
    const targetLine = pane.querySelector(".preview-target-line");
    if (targetLine) targetLine.scrollIntoView({ block: "center", inline: "nearest" });
};

window.paraWorkspaceScrollChat = (pane, force) => {
    let state = chatScrollState.get(pane);
    if (!state) {
        state = { following: true };
        chatScrollState.set(pane, state);
        pane.addEventListener("scroll", () => {
            state.following = pane.scrollHeight - pane.clientHeight - pane.scrollTop < 48;
        }, { passive: true });
    }
    if (force || state.following) {
        state.following = true;
        pane.scrollTop = pane.scrollHeight;
    }
};

document.addEventListener("keydown", event => {
    if (!event.target.matches("textarea[data-chat-input]")) {
        return;
    }
    const composer = event.target.closest(".composer");
    const slashCommand = composer?.querySelector(".slash-command");
    if (slashCommand && (event.key === "Enter" || event.key === "Tab")) {
        event.preventDefault();
        slashCommand.click();
        return;
    }
    if (slashCommand && event.key === "Escape") {
        event.preventDefault();
        event.target.value = "";
        event.target.dispatchEvent(new Event("input", { bubbles: true }));
        return;
    }
    if (event.key !== "Enter" || event.shiftKey || event.isComposing || event.keyCode === 229) {
        return;
    }
    event.preventDefault();
    if (!event.repeat) {
        event.target.closest(".composer").querySelector("[data-chat-send]").click();
    }
});
