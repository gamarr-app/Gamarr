// Ocean Sunset Dark Theme
// Midnight blues and sunlit gold meet fiery oranges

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
const offWhite = '#f5f7fa';

const dark: Theme = {
  textColor: wheat,
  defaultColor: wheat,
  disabledColor: pearlAqua,
  dimColor: darkCyan,
  black,
  white,
  offWhite,
  primaryColor: darkCyan,
  selectedColor: goldenOrange,
  successColor: pearlAqua,
  dangerColor: oxidizedIron,
  warningColor: burntCaramel,
  infoColor: darkCyan,
  queueColor: goldenOrange,
  purple: goldenOrange,
  pink: rustySpice,
  gamarrYellow: goldenOrange,
  helpTextColor: pearlAqua,
  darkGray: darkTeal,
  gray: pearlAqua,
  lightGray: wheat,
  mediumGray: darkCyan,

  // Theme Colors

  themeBlue: goldenOrange,
  themeAlternateYellow: darkCyan,
  themeRed: oxidizedIron,
  themeDarkColor: darkTeal,
  themeLightColor: darkCyan,
  pageBackground: inkBlack,
  pageFooterBackgroud: 'rgba(0, 18, 25, 0.8)',

  torrentColor: pearlAqua,
  usenetColor: darkCyan,

  // Labels
  inverseLabelColor: wheat,
  inverseLabelTextColor: inkBlack,
  disabledLabelColor: darkCyan,
  infoTextColor: inkBlack,

  // Links
  defaultLinkHoverColor: goldenOrange,
  linkColor: darkCyan,
  linkHoverColor: pearlAqua,

  // Header
  pageHeaderBackgroundColor: darkTeal,

  // Sidebar

  sidebarColor: wheat,
  sidebarBackgroundColor: darkTeal,
  sidebarActiveBackgroundColor: darkCyan,

  // Toolbar
  toolbarColor: inkBlack,
  toolbarBackgroundColor: burntCaramel,
  toolbarMenuItemBackgroundColor: darkTeal,
  toolbarMenuItemHoverBackgroundColor: darkCyan,
  toolbarHoverColor: white,
  toolbarLabelColor: inkBlack,

  // Accents
  borderColor: darkCyan,
  inputBorderColor: darkCyan,
  inputBoxShadowColor: 'rgba(0, 95, 115, 0.2)',
  inputFocusBorderColor: goldenOrange,
  inputFocusBoxShadowColor: 'rgba(238, 155, 0, 0.4)',
  inputErrorBorderColor: oxidizedIron,
  inputErrorBoxShadowColor: 'rgba(174, 32, 18, 0.4)',
  inputWarningBorderColor: burntCaramel,
  inputWarningBoxShadowColor: 'rgba(202, 103, 2, 0.4)',
  colorImpairedGradient: darkCyan,
  colorImpairedGradientDark: darkTeal,
  colorImpairedDangerGradient: oxidizedIron,
  colorImpairedWarningGradient: burntCaramel,
  colorImpairedPrimaryGradient: darkCyan,
  colorImpairedGrayGradient: pearlAqua,

  //
  // Buttons

  defaultButtonTextColor: wheat,
  defaultBackgroundColor: darkTeal,
  defaultBorderColor: darkCyan,
  defaultHoverBackgroundColor: darkCyan,
  defaultHoverBorderColor: pearlAqua,

  primaryBackgroundColor: darkCyan,
  primaryBorderColor: darkTeal,
  primaryHoverBackgroundColor: pearlAqua,
  primaryHoverBorderColor: darkCyan,

  successBackgroundColor: pearlAqua,
  successBorderColor: darkCyan,
  successHoverBackgroundColor: '#7ac4aa',
  successHoverBorderColor: pearlAqua,

  warningBackgroundColor: goldenOrange,
  warningBorderColor: burntCaramel,
  warningHoverBackgroundColor: burntCaramel,
  warningHoverBorderColor: rustySpice,

  dangerBackgroundColor: oxidizedIron,
  dangerBorderColor: brownRed,
  dangerHoverBackgroundColor: brownRed,
  dangerHoverBorderColor: '#7a1a1d',

  iconButtonDisabledColor: darkCyan,
  iconButtonHoverColor: pearlAqua,
  iconButtonHoverLightColor: wheat,

  //
  // Modal

  modalBackdropBackgroundColor: 'rgba(0, 18, 25, 0.85)',
  modalBackgroundColor: '#002633',
  modalCloseButtonHoverColor: goldenOrange,

  //
  // Menu
  menuItemColor: wheat,
  menuItemHoverColor: goldenOrange,
  menuItemHoverBackgroundColor: darkCyan,

  //
  // Toolbar

  toobarButtonHoverColor: goldenOrange,
  toobarButtonSelectedColor: goldenOrange,

  //
  // Scroller

  scrollbarBackgroundColor: darkCyan,
  scrollbarHoverBackgroundColor: pearlAqua,

  //
  // Card

  cardBackgroundColor: darkTeal,
  cardShadowColor: inkBlack,
  cardAlternateBackgroundColor: '#003544',
  cardCenterBackgroundColor: '#002633',

  //
  // Alert

  alertDangerBorderColor: oxidizedIron,
  alertDangerBackgroundColor: 'rgba(174, 32, 18, 0.15)',
  alertDangerColor: wheat,

  alertInfoBorderColor: darkCyan,
  alertInfoBackgroundColor: 'rgba(10, 147, 150, 0.15)',
  alertInfoColor: wheat,

  alertSuccessBorderColor: pearlAqua,
  alertSuccessBackgroundColor: 'rgba(148, 210, 189, 0.15)',
  alertSuccessColor: wheat,

  alertWarningBorderColor: burntCaramel,
  alertWarningBackgroundColor: 'rgba(202, 103, 2, 0.15)',
  alertWarningColor: wheat,

  //
  // Slider

  sliderAccentColor: goldenOrange,

  //
  // Form

  inputBackgroundColor: '#002633',
  inputReadOnlyBackgroundColor: inkBlack,
  inputHoverBackgroundColor: 'rgba(148, 210, 189, 0.1)',
  inputSelectedBackgroundColor: 'rgba(238, 155, 0, 0.15)',
  advancedFormLabelColor: goldenOrange,
  disabledCheckInputColor: darkCyan,
  disabledInputColor: darkCyan,

  //
  // Popover

  popoverTitleBackgroundColor: darkTeal,
  popoverTitleBorderColor: darkCyan,
  popoverBodyBackgroundColor: '#002633',
  popoverShadowColor: 'rgba(0, 18, 25, 0.4)',
  popoverArrowBorderColor: '#002633',

  popoverTitleBackgroundInverseColor: darkCyan,
  popoverTitleBorderInverseColor: pearlAqua,
  popoverShadowInverseColor: 'rgba(0, 18, 25, 0.4)',
  popoverArrowBorderInverseColor: 'rgba(0, 95, 115, 0.75)',

  //
  // Calendar

  calendarTodayBackgroundColor: darkCyan,
  calendarBackgroundColor: '#002633',
  calendarBorderColor: darkTeal,
  calendarTextDim: pearlAqua,
  calendarTextDimAlternate: wheat,

  calendarFullColorFilter: 'saturate(70%) brightness(120%)',

  //
  // Table

  tableRowHoverBackgroundColor: 'rgba(10, 147, 150, 0.15)',

  //
  // Game

  addGameBackgroundColor: '#002633',
  gameBackgroundColor: '#002633',
  searchIconContainerBackgroundColor: darkTeal,

  //
  // Misc

  progressBarFrontTextColor: inkBlack,
  progressBarBackTextColor: wheat,
  progressBarBackgroundColor: darkTeal,
  logEventsBackgroundColor: '#002633',
};

export default dark;
