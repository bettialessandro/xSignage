// Caricamento dei media via HTTP (XMLHttpRequest per avere l'avanzamento), un file alla volta.
// Usato da Components/Pages/Media.razor: l'avanzamento viene notificato al componente Blazor.
window.xsUpload = {
  init(input, dotnet) {
    if (input._xsInit) return;
    input._xsInit = true;
    input.addEventListener('change', async () => {
      const files = [...input.files];
      input.value = '';
      if (!files.length) return;
      await dotnet.invokeMethodAsync('UploadStarted', files.length);
      for (let i = 0; i < files.length; i++) {
        const err = await xsUpload.send(files[i], i, files.length, dotnet);
        await dotnet.invokeMethodAsync('UploadFileDone', files[i].name, err);
      }
      await dotnet.invokeMethodAsync('UploadFinished');
    });
  },
  send(file, index, count, dotnet) {
    return new Promise(resolve => {
      const xhr = new XMLHttpRequest();
      const url = new URL('api/media/upload', document.baseURI);
      url.searchParams.set('name', file.name);
      xhr.open('POST', url);
      xhr.setRequestHeader('X-XSignage-Upload', '1');
      xhr.setRequestHeader('Content-Type', file.type || 'application/octet-stream');
      let last = 0;
      xhr.upload.onprogress = e => {
        const now = Date.now();
        if (now - last < 300 && e.loaded < e.total) return; // non intasare il circuito Blazor
        last = now;
        dotnet.invokeMethodAsync('UploadProgress', file.name, index, count, e.loaded, e.total || file.size).catch(() => {});
      };
      xhr.onload = () => {
        let data = null;
        try { data = JSON.parse(xhr.responseText); } catch { }
        if (xhr.status >= 200 && xhr.status < 300 && data && data.id) resolve(null);
        else if (data && data.error) resolve(data.error);
        else if (xhr.status === 404 || xhr.status === 413)
          resolve(`${file.name}: file troppo grande per il server (limite di IIS/web.config).`);
        else if (!data && xhr.status === 200)
          resolve(`${file.name}: sessione scaduta, accedi di nuovo.`);
        else resolve(`${file.name}: errore ${xhr.status}.`);
      };
      xhr.onerror = () => resolve(`${file.name}: connessione interrotta durante il caricamento.`);
      xhr.send(file);
    });
  }
};
