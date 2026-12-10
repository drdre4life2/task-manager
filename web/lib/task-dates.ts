const localDatePattern = /^(\d{4})-(\d{2})-(\d{2})T(\d{2}):(\d{2})(?::(\d{2})(?:\.(\d{1,3}))?)?$/;

export function localDateTimeToUtc(value: string): string | null {
  const match = localDatePattern.exec(value);
  if (!match) return null;

  const [, y, m, d, h, min, sec = "0", fraction = ""] = match;
  const [year, month, day, hour, minute, second] = [y, m, d, h, min, sec].map(Number);
  const milliseconds = Number(fraction.padEnd(3, "0"));
  if (year < 1) return null;

  const date = new Date(0);
  date.setFullYear(year, month - 1, day);
  date.setHours(hour, minute, second, milliseconds);
  if (date.getFullYear() !== year || date.getMonth() !== month - 1 || date.getDate() !== day ||
      date.getHours() !== hour || date.getMinutes() !== minute || date.getSeconds() !== second) {
    return null;
  }

  const iso = date.toISOString();
  return iso.startsWith("0000-") || !/^\d{4}-/.test(iso) ? null : iso;
}

export function utcToLocalDateTime(instant: string): string {
  const date = new Date(instant);
  if (!Number.isFinite(date.getTime())) return "";

  const pad = (value: number) => String(value).padStart(2, "0");
  const day = `${String(date.getFullYear()).padStart(4, "0")}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}`;
  const time = `${pad(date.getHours())}:${pad(date.getMinutes())}`;
  const seconds = date.getSeconds();
  const milliseconds = date.getMilliseconds();
  if (milliseconds) return `${day}T${time}:${pad(seconds)}.${String(milliseconds).padStart(3, "0")}`;
  return seconds ? `${day}T${time}:${pad(seconds)}` : `${day}T${time}`;
}

export function formatTaskInstant(instant: string): string {
  return new Intl.DateTimeFormat(undefined, { dateStyle: "medium", timeStyle: "short" }).format(new Date(instant));
}
