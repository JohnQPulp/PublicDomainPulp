function createLineButtons(i) {
  return `<button onclick="setPos(${i})">Line ${i}</button><button class='copyLinkBtn' onclick="copyClick(event, ${i})"></button>`;
}
let bookmarks = [];
function populateBookmarks() {
  const bookmarksList = document.querySelector("#menu-bookmarks > ul");
  bookmarksList.innerHTML = bookmarks.map(p => {
    const line = htmlArr[p].replace(/<p class='[ef]'>.*?<\/p>/g, "").replace(/<b class='speaker'>.*?<\/b>/g, "").replace(/<h\d class='heading'>(.*?)<span>(.*?)<\/span><\/h\d>/g, "$1: $2").replace("<br>", " ").replace(/<.*?>/g, "");
    return `<li><span>${createLineButtons(p)}: ${line}</span></li>`
  }).join("\n");
}
function updateBookmarkBtn() {
  const bookmarkBtn = document.getElementById("bookmarkBtn");
  bookmarkBtn.classList.toggle("bookmarked", bookmarks.indexOf(pos) !== -1);
}
function bookmarkClick() {
  const index = bookmarks.indexOf(pos);
  if (index === -1) {
    bookmarks.push(pos);
  } else {
    bookmarks.splice(index, 1);
  }
  bookmarks.sort((a, b) => a - b);
  populateBookmarks();
  updateBookmarkBtn();
  localStorage.setItem(getLocalStorageKey('b'), JSON.stringify(bookmarks));
}
window.addEventListener("posUpdate", e => {
  if (autoplay && !e.detail.isAutoNext) toggleAuto();
  updateBookmarkBtn();
  document.getElementById("linecount").innerHTML = "<b>Line:</b> " + pos + "/" + (htmlArr.length - 1);
  document.getElementById("progress").value = pos;
});
window.addEventListener("load", e => {
  const bookmarksString = localStorage.getItem(getLocalStorageKey('b'));
  if (bookmarksString) {
    bookmarks = JSON.parse(bookmarksString);
  }
  populateBookmarks();
  const tocList = document.querySelector("#menu-toc > ul");
  let level = 0;
  let ulHtml = "";
  headers.forEach(headerStr => {
    headerArr = headerStr.split('|');
    let line = parseInt(headerArr[0]);
    let hLevel = parseInt(headerArr[1]);
    let headerText = headerArr[2];
    if (hLevel > level) {
      ulHtml += "<ul>";
    } else if (hLevel < level) {
      ulHtml += "</ul>";
    }
    level = hLevel;
    ulHtml += `<li><span><b>${headerText}</b> ${createLineButtons(line)}</span></li>`;
  });
  ulHtml += "</ul>";
  tocList.outerHTML = ulHtml;
  document.getElementById("progress").max = htmlArr.length - 1;
});
function copyClick(e, i) {
  e.target.classList.toggle('copied', true);
  setTimeout(() => e.target.classList.toggle('copied', false), 1000);

  const url = new URL(window.location.href);
  url.search = "";
  url.searchParams.set("l", i.toString());
  navigator.clipboard.writeText(url.toString());
}
let isFullscreen = false;
function toggleFullscreen() {
  if (isFullscreen) {
    if (document.exitFullscreen) {
      document.exitFullscreen().catch(exitFullscreen);
    } else {
      exitFullscreen();
    }
  } else {
    if (document.documentElement.requestFullscreen) {
      document.documentElement.requestFullscreen().catch(enterFullscreen);
    } else {
      enterFullscreen();
    }
  }
}
document.addEventListener("keydown", function (e) {
  if (e.ctrlKey || e.metaKey) return;

  if (e.key === "f" || e.key === "F") {
    toggleFullscreen();
  } else if (e.key === "h" || e.key === "H") {
    bookmarkClick();
  } else if (e.key === "p" || e.key === "P") {
    toggleAuto();
  }
});
addEventListener("fullscreenchange", (event) => {
  if (document.fullscreenElement) {
    enterFullscreen();
  } else {
    exitFullscreen();
  }
});
function enterFullscreen() {
  isFullscreen = true;
  setWindowProps("min(1vw, calc(1376vh / 768))", "min(1vh, calc(768vw / 1376))");
  document.getElementById("appwrapper").classList.toggle("fullscreen", true);
  document.getElementById("appwrapper").scrollIntoView({behavior: "instant"});
  document.getElementById("fullscreenToggle").classList.add("btnActive");
  document.querySelector('meta[name="viewport"]').setAttribute('content', 'width=device-width, initial-scale=1.0, viewport-fit=cover');
}
function exitFullscreen() {
  isFullscreen = false;
  setWindowProps("var(--vwBaseUnit)", "var(--vhBaseUnit)");
  document.getElementById("appwrapper").classList.toggle("fullscreen", false);
  document.getElementById("fullscreenToggle").classList.remove("btnActive");
  document.querySelector('meta[name="viewport"]').setAttribute('content', 'width=device-width, initial-scale=1.0');
}
function tryExitFullscreen() {
  if (isFullscreen) {
    toggleFullscreen();
  }
}
if (screen.orientation) {
  screen.orientation.addEventListener('change', tryExitFullscreen);
} else {
  window.addEventListener('orientationchange', tryExitFullscreen);
}
function setWindowProps(vwUnit, vhUnit) {
  document.getElementsByTagName("main")[0].style.setProperty("--vwRefUnit", vwUnit);
  document.getElementsByTagName("main")[0].style.setProperty("--vhRefUnit", vhUnit);
}
let autoplayCounter = 0;
let autoplay = false;
let autoplayDial = 100;
function toggleAuto() {
  autoplay = !autoplay;
  if (autoplay) {
    document.getElementById("autoToggle").classList.add("btnActive");
    autoCallback(++autoplayCounter);
  } else {
    document.getElementById("autoToggle").classList.remove("btnActive");
  }
}
function autoCallback(counter) {
  setTimeout(() => {
    if (autoplay && counter === autoplayCounter) {
      nextPulp(true);
      autoCallback(counter);
    }
  }, 100 + (200 - autoplayDial) * 9 + (40 + getVisibleText().length) * Math.pow(10, 2 - autoplayDial / 100));
}
function getVisibleText() {
  let str = htmlArr[pos];
  if (!editorializing) str = str.replace(/<p class='e'>.*?<\/p>/g, '');
  return str.replace(/<.*?>/g, "");
}
function setFontSize(fontNumber) {
  document.getElementById("app").style.setProperty('--vnFontSize', Math.floor(fontNumber / 100) + '.' + (Math.floor(fontNumber / 10) % 10) + (fontNumber % 10));
}
function setFontSizeReally(fontNumber) {
  document.getElementById("app").style.setProperty('--vnFontSizeReally', Math.floor(fontNumber / 100) + '.' + (Math.floor(fontNumber / 10) % 10) + (fontNumber % 10) + "em");
}
function setSpeakerSize(speakerSize) {
  document.getElementById("app").style.setProperty('--speakerSize', Math.pow(2, speakerSize / 100) + "em");
}
function setDialogueFontWeight(fontWeight) {
  document.getElementById("app").style.setProperty('--vnDialogueFontWeight', fontWeight);
}
function setLineHeight(lineHeight) {
  document.getElementById("app").style.setProperty('--vnLineHeight', Math.floor(lineHeight / 100) + '.' + (Math.floor(lineHeight / 10) % 10) + (lineHeight % 10));
}
function setAutoSpeed(speed) {
  autoplayDial = speed;
}