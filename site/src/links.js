export const github='https://github.com/zzXTion/PROJECT-OASIS'
export const releaseUrl=github+'/releases/latest'
export const windowsZip=releaseUrl+'/download/PROJECT-OASIS-Windows-x64.zip'
export const checksums=releaseUrl+'/download/SHA256SUMS.txt'
export const fluxer='https://fluxer.gg/tcIoCmYG'

// A Pages site can live in a project directory rather than at the origin.
export const workshopUrl=page=>new URL('vehicles/index.html',page).href
export const guideUrl=page=>new URL('guide/',page).href
