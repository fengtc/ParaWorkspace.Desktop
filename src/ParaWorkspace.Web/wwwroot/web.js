const menu = document.querySelector("#web-menu");
function showMenu(open) {
    document.body.classList.toggle("menu-open", open);
    menu.setAttribute("aria-expanded", String(open));
}
menu.addEventListener("click", () => showMenu(!document.body.classList.contains("menu-open")));
document.addEventListener("click", event => {
    if (event.target.closest(".project-link")) return;
    if (!event.target.closest("#web-menu") && (event.target.closest("button") || !event.target.closest(".sidebar"))) showMenu(false);
});
document.addEventListener("keydown", event => { if (event.key === "Escape") showMenu(false); });
