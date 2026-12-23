declare const __SERVER_VERSION__: string;
export const SERVER_VERSION: string = typeof __SERVER_VERSION__ !== "undefined" ? __SERVER_VERSION__ : "dev";
