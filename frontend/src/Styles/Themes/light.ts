// Ocean Sunset Light Theme
// Warm sunlit tones with cool ocean accents

import Theme from './Theme';

// Ocean Sunset Palette
const inkBlack = '#001219';
const darkTeal = '#005F73';
const darkCyan = '#0A9396';
const pearlAqua = '#94D2BD';
const wheat = '#E9D8A6';
const goldenOrange = '#EE9B00';
const burntCaramel = '#CA6702';
const rustySpice = '#BB3E03';
const oxidizedIron = '#AE2012';
const brownRed = '#9B2226';

// Supporting colors
const black = '#000';
const white = '#fff';
const offWhite = '#FDF8EC';
const lightWheat = '#F5EED6';
const mossGreen = '#4A7C2A';

const light: Theme = {
  textColor: inkBlack,
  defaultColor: inkBlack,
  disabledColor: darkCyan,
  dimColor: darkTeal,
  black,
  white,
  offWhite,
  primaryColor: darkCyan,
  selectedColor: goldenOrange,
  successColor: mossGreen,
  dangerColor: oxidizedIron,
  warningColor: burntCaramel,
  infoColor: darkCyan,
  queueColor: goldenOrange,
  purple: goldenOrange,
  pink: rustySpice,
  gamarrYellow: goldenOrange,
  helpTextColor: darkTeal,
  darkGray: darkTeal,
  gray: darkCyan,
  lightGray: pearlAqua,
  mediumGray: darkCyan,

  // Theme Colors

  themeBlue: goldenOrange,
  themeAlternateYellow: darkCyan,
  themeRed: oxidizedIron,
  themeDarkColor: darkTeal,
  themeLightColor: darkCyan,
  pageBackground: offWhite,
  pageFooterBackgroud: lightWheat,

  torrentColor: darkCyan,
  usenetColor: darkTeal,

  // Labels
  inverseLabelColor: wheat,
  inverseLabelTextColor: inkBlack,
  disabledLabelColor: darkCyan,
  infoTextColor: white,

  // Links
  defaultLinkHoverColor: goldenOrange,
  linkColor: darkCyan,
  linkHoverColor: darkTeal,

  // Header
  pageHeaderBackgroundColor: darkTeal,

  // Sidebar

  sidebarColor: wheat,
  sidebarBackgroundColor: darkTeal,
  sidebarActiveBackgroundColor: darkCyan,

  // Toolbar
  toolbarColor: inkBlack,
  toolbarBackgroundColor: goldenOrange,
  toolbarMenuItemBackgroundColor: darkTeal,
  toolbarMenuItemHoverBackgroundColor: darkCyan,
  toolbarHoverColor: darkTeal,
  toolbarLabelColor: inkBlack,

  // Accents
  borderColor: pearlAqua,
  inputBorderColor: pearlAqua,
  inputBoxShadowColor: 'rgba(10, 147, 150, 0.1)',
  inputFocusBorderColor: goldenOrange,
  inputFocusBoxShadowColor: 'rgba(238, 155, 0, 0.3)',
  inputErrorBorderColor: oxidizedIron,
  inputErrorBoxShadowColor: 'rgba(174, 32, 18, 0.3)',
  inputWarningBorderColor: burntCaramel,
  inputWarningBoxShadowColor: 'rgba(202, 103, 2, 0.3)',
  colorImpairedGradient: white,
  colorImpairedGradientDark: lightWheat,
  colorImpairedDangerGradient: oxidizedIron,
  colorImpairedWarningGradient: burntCaramel,
  colorImpairedPrimaryGradient: darkCyan,
  colorImpairedGrayGradient: pearlAqua,

  //
  // Buttons

  defaultButtonTextColor: inkBlack,
  defaultBackgroundColor: white,
  defaultBorderColor: pearlAqua,
  defaultHoverBackgroundColor: lightWheat,
  defaultHoverBorderColor: darkCyan,

  primaryBackgroundColor: darkCyan,
  primaryBorderColor: darkTeal,
  primaryHoverBackgroundColor: darkTeal,
  primaryHoverBorderColor: inkBlack,

  successBackgroundColor: darkCyan,
  successBorderColor: darkTeal,
  successHoverBackgroundColor: darkTeal,
  successHoverBorderColor: inkBlack,

  warningBackgroundColor: goldenOrange,
  warningBorderColor: burntCaramel,
  warningHoverBackgroundColor: burntCaramel,
  warningHoverBorderColor: rustySpice,

  dangerBackgroundColor: oxidizedIron,
  dangerBorderColor: brownRed,
  dangerHoverBackgroundColor: brownRed,
  dangerHoverBorderColor: '#7a1a1d',

  iconButtonDisabledColor: pearlAqua,
  iconButtonHoverColor: darkCyan,
  iconButtonHoverLightColor: wheat,

  //
  // Modal

  modalBackdropBackgroundColor: 'rgba(0, 18, 25, 0.6)',
  modalBackgroundColor: white,
  modalCloseButtonHoverColor: goldenOrange,

  //
  // Menu
  menuItemColor: wheat,
  menuItemHoverColor: goldenOrange,
  menuItemHoverBackgroundColor: lightWheat,

  //
  // Toolbar

  toobarButtonHoverColor: goldenOrange,
  toobarButtonSelectedColor: goldenOrange,

  //
  // Scroller

  scrollbarBackgroundColor: pearlAqua,
  scrollbarHoverBackgroundColor: darkCyan,

  //
  // Card

  cardBackgroundColor: white,
  cardShadowColor: pearlAqua,
  cardAlternateBackgroundColor: lightWheat,
  cardCenterBackgroundColor: white,

  //
  // Alert

  alertDangerBorderColor: '#e8c4c4',
  alertDangerBackgroundColor: '#fdf2f2',
  alertDangerColor: brownRed,

  alertInfoBorderColor: pearlAqua,
  alertInfoBackgroundColor: '#e8f6f3',
  alertInfoColor: darkTeal,

  alertSuccessBorderColor: pearlAqua,
  alertSuccessBackgroundColor: '#e8f6f3',
  alertSuccessColor: darkTeal,

  alertWarningBorderColor: wheat,
  alertWarningBackgroundColor: '#fef9ec',
  alertWarningColor: burntCaramel,

  //
  // Slider

  sliderAccentColor: goldenOrange,

  //
  // Form

  inputBackgroundColor: white,
  inputReadOnlyBackgroundColor: lightWheat,
  inputHoverBackgroundColor: offWhite,
  inputSelectedBackgroundColor: wheat,
  advancedFormLabelColor: goldenOrange,
  disabledCheckInputColor: pearlAqua,
  disabledInputColor: darkCyan,

  //
  // Popover

  popoverTitleBackgroundColor: lightWheat,
  popoverTitleBorderColor: wheat,
  popoverBodyBackgroundColor: white,
  popoverShadowColor: 'rgba(0, 18, 25, 0.15)',
  popoverArrowBorderColor: white,

  popoverTitleBackgroundInverseColor: darkCyan,
  popoverTitleBorderInverseColor: pearlAqua,
  popoverShadowInverseColor: 'rgba(0, 18, 25, 0.2)',
  popoverArrowBorderInverseColor: 'rgba(0, 95, 115, 0.75)',

  //
  // Calendar

  calendarTodayBackgroundColor: wheat,
  calendarBackgroundColor: lightWheat,
  calendarBorderColor: pearlAqua,
  calendarTextDim: darkTeal,
  calendarTextDimAlternate: inkBlack,

  calendarFullColorFilter: 'brightness(40%)',

  //
  // Table

  tableRowHoverBackgroundColor: lightWheat,

  //
  // Game

  addGameBackgroundColor: lightWheat,
  gameBackgroundColor: offWhite,
  searchIconContainerBackgroundColor: offWhite,

  //
  // Misc

  progressBarFrontTextColor: white,
  progressBarBackTextColor: inkBlack,
  progressBarBackgroundColor: white,
  logEventsBackgroundColor: white,
};

export default light;
