const formularios = new WeakMap();

export async function actualizar(ancla, errores, enfocar, referencia) {
    const formulario = ancla.closest("form");
    if (!formulario) throw new Error("No se encontró el formulario para mostrar sus errores.");
    if (!formularios.has(formulario)) {
        const controller = new AbortController();
        const cambiar = event => {
            const campo = event.target;
            if (campo instanceof HTMLElement && campo.dataset.validationNative === "true") {
                setTimeout(() => {
                    if (!controller.signal.aborted)
                        referencia.invokeMethodAsync("CambiarCampoNativo", campo.dataset.validationField);
                }, 0);
            }
        };
        formulario.addEventListener("input", cambiar, { signal: controller.signal });
        formulario.addEventListener("change", cambiar, { signal: controller.signal });
        formularios.set(formulario, controller);
    }
    const campos = [...formulario.querySelectorAll("[data-validation-field]")];
    const nombres = new Set(errores);
    for (const campo of campos) {
        const invalido = nombres.has(campo.dataset.validationField);
        campo.classList.toggle("is-invalid", invalido);
        if (invalido) campo.setAttribute("aria-invalid", "true");
        else campo.removeAttribute("aria-invalid");
    }

    if (!enfocar || errores.length === 0) return;
    const campo = campos.find(elemento => nombres.has(elemento.dataset.validationField) && !elemento.disabled);
    if (!campo) {
        console.error("No se encontró un campo editable para los errores del formulario.", errores);
        return;
    }

    const panel = campo.closest('[role="tabpanel"][hidden]');
    if (panel) {
        const boton = document.getElementById(panel.getAttribute("aria-labelledby"));
        if (!boton) throw new Error("No se encontró la pestaña del campo incorrecto.");
        boton.click();
        await new Promise((resolve, reject) => {
            const observer = new MutationObserver(() => {
                if (!panel.hidden) {
                    clearTimeout(timeout);
                    observer.disconnect();
                    resolve();
                }
            });
            const timeout = setTimeout(() => {
                observer.disconnect();
                reject(new Error("No se pudo abrir la pestaña del campo incorrecto."));
            }, 5000);
            observer.observe(panel, { attributes: true, attributeFilter: ["hidden"] });
            if (!panel.hidden) {
                clearTimeout(timeout);
                observer.disconnect();
                resolve();
            }
        });
    }
    campo.scrollIntoView({ block: "center", behavior: "instant" });
    campo.focus({ preventScroll: true });
    if ((campo instanceof HTMLInputElement && ["text", "tel", "email", "search", "url", "password"].includes(campo.type)) ||
        campo instanceof HTMLTextAreaElement) campo.select();
}

export function desconectar(ancla) {
    const formulario = ancla.closest("form");
    if (formulario) {
        formularios.get(formulario)?.abort();
        formularios.delete(formulario);
    }
}
