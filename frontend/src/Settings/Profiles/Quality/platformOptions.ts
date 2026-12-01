// The API serializes PlatformFamily as camelCase enum names (not numbers), so
// the option keys must be those names or the saved values never match an
// option and the selection appears to be lost.
export const platformOptions = [
  { key: 'pc', value: 'PC', order: 1 },
  { key: 'linux', value: 'Linux', order: 2 },
  { key: 'mac', value: 'Mac', order: 3 },
  { key: 'playStation', value: 'PlayStation', order: 4 },
  { key: 'sonyPS3', value: 'Sony PlayStation 3', order: 4.1 },
  { key: 'sonyPSP', value: 'Sony PSP', order: 4.2 },
  { key: 'sonyPSVita', value: 'Sony PlayStation Vita', order: 4.3 },
  { key: 'xbox', value: 'Xbox', order: 5 },
  { key: 'nintendo', value: 'Nintendo', order: 6 },
  { key: 'nintendoSwitch', value: 'Nintendo Switch', order: 7 },
  { key: 'nintendoSwitch2', value: 'Nintendo Switch 2', order: 7.5 },
  { key: 'nintendoWiiU', value: 'Nintendo Wii U', order: 8 },
  { key: 'nintendoWii', value: 'Nintendo Wii', order: 9 },
  { key: 'nintendo3DS', value: 'Nintendo 3DS', order: 10 },
  { key: 'nintendoDSi', value: 'Nintendo DSi', order: 10.5 },
  { key: 'nintendoDS', value: 'Nintendo DS', order: 11 },
  { key: 'nintendoGBA', value: 'Nintendo Game Boy Advance', order: 12 },
  { key: 'nintendoGBC', value: 'Nintendo Game Boy Color', order: 13 },
  { key: 'nintendoGB', value: 'Nintendo Game Boy', order: 14 },
  { key: 'nintendoNES', value: 'Nintendo Entertainment System', order: 15 },
  {
    key: 'nintendoSNES',
    value: 'Super Nintendo Entertainment System',
    order: 16,
  },
  { key: 'nintendoN64', value: 'Nintendo 64', order: 17 },
  { key: 'nintendoFDS', value: 'Family Computer Disk System', order: 18 },
  { key: 'nintendoVirtualBoy', value: 'Virtual Boy', order: 19 },
  { key: 'nintendoPokemonMini', value: 'Pokemon Mini', order: 20 },
];
