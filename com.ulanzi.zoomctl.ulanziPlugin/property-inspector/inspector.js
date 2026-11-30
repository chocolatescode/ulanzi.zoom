// Wspólny skrypt paneli ustawień: każde pole formularza z atrybutem name to jedno ustawienie.
const form = () => document.getElementById("property-inspector");
const fields = () => (form() ? [...form().querySelectorAll("[name]")] : []);

function readForm() {
  const s = {};
  for (const el of fields()) s[el.name] = el.type === "checkbox" ? el.checked : el.value;
  return s;
}

function fillForm(param) {
  const p = param && typeof param === "object" ? param : {};
  for (const el of fields()) {
    const v = p[el.name] ?? el.dataset.default ?? "";
    if (el.type === "checkbox") el.checked = v === true || v === "true"; else el.value = v;
  }
  update();
}

// Pola z data-show="pole=wartość" są widoczne tylko przy danej wartości.
function update() {
  document.querySelectorAll("[data-show]").forEach((el) => {
    const [k, v] = el.dataset.show.split("=");
    const f = form() && form().querySelector(`[name="${k}"]`);
    el.classList.toggle("hidden-row", !f || f.value !== v);
  });
}

let timer = 0;
function send() {
  update();
  clearTimeout(timer);
  timer = setTimeout(() => $UD.sendParamFromPlugin(readForm()), 150);
}

$UD.connect();
$UD.onConnected(() => {
  document.querySelector(".uspi-wrapper").classList.remove("hidden");
  if (form()) { form().addEventListener("change", send); form().addEventListener("input", send); }
  update();
});
$UD.onAdd((j) => j && fillForm(j.param));
$UD.onParamFromApp((j) => j && fillForm(j.param));
